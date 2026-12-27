using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace AmlutoConnector.Core;

public enum VpnState { Off, Connecting, NeedsSignIn, Connected, Reconnecting, Disconnecting, Failed }

/// <summary>What OpenVPN asks for. <paramref name="Refused"/> is true when the server refused the last answer.</summary>
public sealed record SignInRequest(bool KeyPassword, CodeMode Code, string? CodeText, bool Refused);

/// <summary>
/// One VPN connection. OpenVPN's Windows service starts openvpn.exe; this class then controls it through the
/// management interface. Commands go one at a time, because OpenVPN drops commands that arrive together.
/// </summary>
public sealed class VpnConnection
{
    readonly Queue<string> _waiting = new();
    readonly object _gate = new();
    NetworkStream? _stream;
    bool _busy, _stop, _refused, _wasConnected;
    int _pid;
    string? _error;

    public VpnState State { get; private set; } = VpnState.Connecting;   // from the first moment, so that a click shows at once
    public string? Error { get; private set; }
    public SignInRequest? Request { get; private set; }
    public DateTime? ConnectedSince { get; private set; }
    public string? TunnelAddress { get; private set; }
    /// <summary>The server that the user typed in place of the one in the profile.</summary>
    public string? Server { get; private set; }
    ProfileChange? _change; string? _copy;
    /// <summary>OpenVPN has read its options before the first hold, so the copy with the keys can go.</summary>
    void DropCopy() { if (_copy is { } f) try { File.Delete(f); _copy = null; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    public string? TunnelAddress6 { get; private set; }
    public string? RemoteAddress { get; private set; }
    public string? RemotePort { get; private set; }
    public string? LocalAddress { get; private set; }
    public long BytesIn { get; private set; }
    public long BytesOut { get; private set; }

    /// <summary>These come on a background thread.</summary>
    public event Action? Changed;
    public event Action? Traffic;
    /// <summary>For tests: control messages, without the values of answers.</summary>
    public event Action<string>? Trace;

    void Set(VpnState s) { State = s; Changed?.Invoke(); }

    public static string LogFile(Profile p) => Path.Combine(AppData.LogFolder, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(p.Id + p.Hash)))[..12] + ".log");

    /// <summary>Runs the connection until it ends. Never throws; the result is in <see cref="State"/>.</summary>
    public async Task RunAsync(Profile profile, bool commandsAccepted, ProfileChange? change = null)
    {
        _change = change is { IsEmpty: false } ? change : null; Server = _change?.Host;
        Set(VpnState.Connecting);
        try
        {
            if (profile.Text.Warnings.Count > 0 && !commandsAccepted)
                throw new InvalidOperationException(L.T("This profile can run programs on your PC, and you did not accept that."));
            await RunCoreAsync(profile, commandsAccepted).ConfigureAwait(false);
        }
        catch (TimeoutException) { _error ??= L.T("The OpenVPN service does not answer. Restart the PC and try again."); }
        catch (Exception e) when (e is IOException or SocketException or UnauthorizedAccessException or InvalidOperationException or OperationCanceledException)
        { if (!_stop) _error ??= e.Message; }
        await EndProcessAsync().ConfigureAwait(false); DropCopy();
        Request = null; Error = _stop ? null : _error ?? ReadLogError(profile) ?? L.T("The connection ended.");
        Set(Error is null ? VpnState.Off : VpnState.Failed);
    }

    async Task RunCoreAsync(Profile profile, bool commandsAccepted)
    {
        Directory.CreateDirectory(AppData.LogFolder);
        string log = LogFile(profile); File.WriteAllText(log, "");
        if (_change is not null) _copy = _change.WriteCopy(profile);
        int port = FreePort();
        string secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));

        using var pipe = new NamedPipeClientStream(".", @"openvpn\service", PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(3000).ConfigureAwait(false);
        pipe.ReadMode = PipeTransmissionMode.Message;
        // --log is first, so that an error in the profile reaches the log. Options after --config win over the profile.
        // More detail than 4 is for developers of OpenVPN: it can show parts of keys.
        string options = $"--log \"{log}\" --config \"{_copy ?? Path.GetFileName(profile.Path)}\" --script-security {(commandsAccepted && profile.Text.Warnings.Count > 0 ? 2 : 1)} " +
            $"--management 127.0.0.1 {port} stdin --management-query-passwords --management-hold --auth-retry interact --verb {Math.Clamp(profile.Text.Verb ?? 3, 1, 4)}";
        await pipe.WriteAsync(Encoding.Unicode.GetBytes($"{Path.GetDirectoryName(profile.Path)}\0{options}\0{secret}\n\0")).ConfigureAwait(false);
        var buffer = new byte[8192];
        using (var limit = new CancellationTokenSource(10000))
        {
            int n = await pipe.ReadAsync(buffer, limit.Token).ConfigureAwait(false);
            string[] reply = Encoding.Unicode.GetString(buffer, 0, n).TrimEnd('\0').Split('\n');
            if (Convert.ToInt64(reply[0].Trim(), 16) != 0)
                throw new InvalidOperationException(string.Join(' ', reply.Skip(1).Where(r => !r.TrimStart().StartsWith("0x"))).Trim());
            _pid = Convert.ToInt32(reply[1].Trim(), 16);
        }
        AppData.Save("running.json", new RunningProcess { Pid = _pid, Port = port });

        using var tcp = new TcpClient { NoDelay = true };
        for (int i = 0; ; i++)
        {
            if (_stop) return;
            try { await tcp.ConnectAsync(IPAddress.Loopback, port).ConfigureAwait(false); break; }
            catch (SocketException) when (i < 50 && Exists(_pid)) { await Task.Delay(40).ConfigureAwait(false); }
            catch (SocketException) { return; }   // it ended at once; the log says why
        }
        // Never give the secret to another program that took the port first.
        if (TcpOwner.Of(port) != _pid) throw new InvalidOperationException(L.T("Another program uses the control port. Try again."));
        _stream = tcp.GetStream();
        using var reader = new StreamReader(_stream, new UTF8Encoding(false));
        // OpenVPN loses the secret when it comes before this prompt. The prompt has no line end.
        var prompt = new StringBuilder(); var one = new char[1];
        using (var limit = new CancellationTokenSource(10000))
            while (!prompt.ToString().EndsWith("ENTER PASSWORD:"))
            {
                if (await reader.ReadAsync(one, limit.Token).ConfigureAwait(false) == 0) return;
                prompt.Append(one[0]);
            }
        Trace?.Invoke("prompt"); _stream.Write(Encoding.UTF8.GetBytes(secret + "\n"));
        while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line) Handle(line);
    }

    void Handle(string line)
    {
        if (!line.StartsWith(">BYTECOUNT")) Trace?.Invoke("< " + line);
        if (line.Contains("SUCCESS: password is correct")) { Send("state on"); Send("bytecount 1"); if (_stop) Send("signal SIGTERM"); }
        else if (line.StartsWith("SUCCESS:") || line.StartsWith("ERROR:")) Next();
        // Once for each >HOLD only. A second release can cancel the sign-in request that follows.
        else if (line.StartsWith(">HOLD:")) { DropCopy(); if (line.Contains("Waiting")) Release(line); }
        else if (line.StartsWith(">BYTECOUNT:"))
        {
            string[] b = line[11..].Split(',');
            BytesIn = long.Parse(b[0]); BytesOut = long.Parse(b[1]); Traffic?.Invoke();
        }
        else if (line.StartsWith(">STATE:")) OnState(line[7..].Split(','));
        else if (line.StartsWith(">PASSWORD:")) OnPassword(line[10..]);
        else if (line.StartsWith(">FATAL:")) _error = Explain(line[7..]);
    }

    /// <summary>
    /// OpenVPN tells how many seconds to wait before the next try, for example when the server name cannot be found, and leaves
    /// the wait to the app. The wait is 15 seconds or less, so that the VPN comes back soon after the network does. After a
    /// refused sign-in there is no wait, because the user must type first.
    /// </summary>
    async void Release(string line)
    {
        _ = int.TryParse(line[(line.LastIndexOf(':') + 1)..], out int seconds);
        if (seconds > 0 && !_refused) await Task.Delay(TimeSpan.FromSeconds(Math.Min(seconds, 15))).ConfigureAwait(false);
        if (!_stop) Send("hold release");
    }

    void OnState(string[] f)
    {
        string name = f[1], detail = f.Length > 2 ? f[2] : "";
        if (_stop) return;
        if (name == "CONNECTED")
        {
            _refused = false; _wasConnected = true; Request = null; ConnectedSince ??= DateTime.UtcNow;
            string? Field(int i) => f.Length > i && f[i] != "" ? f[i] : null;
            TunnelAddress = Field(3); RemoteAddress = Field(4); RemotePort = Field(5); LocalAddress = Field(6); TunnelAddress6 = Field(8);
            Error = detail == "ERROR" ? L.T("Connected, but Windows did not accept all network routes. Some addresses may not work.") : null;
            Set(VpnState.Connected);
        }
        else if (name == "RECONNECTING")
        {
            if (detail == "auth-failure") _refused = true;
            Set(_wasConnected ? VpnState.Reconnecting : VpnState.Connecting);
        }
    }

    void OnPassword(string text)
    {
        if (text.StartsWith("Verification Failed")) { _refused = true; return; }
        if (!text.StartsWith("Need '")) return;   // for example a session token; never keep or log it
        string what = text[6..text.IndexOf('\'', 6)];
        if (what is not ("Auth" or "Private Key"))
        { _error = L.T("The profile asks for \u201c{0}\u201d, which this app does not support yet.", what); Send("signal SIGTERM"); return; }
        var mode = CodeMode.None; string? codeText = null;
        int sc = text.IndexOf(" SC:", StringComparison.Ordinal);
        if (sc > 0 && text.IndexOf(',', sc) is var comma and > 0)
        {
            mode = (int.Parse(text[(sc + 4)..comma]) & 2) != 0 ? CodeMode.Joined : CodeMode.Separate;
            codeText = text[(comma + 1)..];
        }
        Request = new(what == "Private Key", mode, codeText, _refused);
        Set(VpnState.NeedsSignIn);
    }

    /// <summary>Answers the current request. The code is used once and not kept.</summary>
    public void SignIn(string user, string password, string code)
    {
        if (Request is not { } r) return;
        Request = null; _refused = false;
        if (r.KeyPassword) Send($"password \"Private Key\" {Quote(password)}");
        else
        {
            string value = r.Code switch
            {
                CodeMode.Joined => password + code,
                CodeMode.Separate => $"SCRV1:{B64(password)}:{B64(code)}",
                _ => password,
            };
            Send($"username \"Auth\" {Quote(user)}"); Send($"password \"Auth\" {Quote(value)}");
        }
        Set(_wasConnected ? VpnState.Reconnecting : VpnState.Connecting);
    }

    public void Stop()
    {
        if (_stop || State is VpnState.Off or VpnState.Failed) return;
        _stop = true; Request = null; Set(VpnState.Disconnecting);
        lock (_gate) _waiting.Clear();
        if (_stream is not null) Send("signal SIGTERM");
    }

    /// <summary>Connects again at once, for example after sleep, without the wait for a time-out.</summary>
    public void Reconnect() { if (State == VpnState.Connected && !_stop) Send("signal SIGUSR1"); }

    void Send(string command)
    {
        lock (_gate) { if (_busy) { _waiting.Enqueue(command); return; } _busy = true; }
        Write(command);
    }

    void Next()
    {
        string? c;
        lock (_gate) { if (!_waiting.TryDequeue(out c)) { _busy = false; return; } }
        Write(c);
    }

    void Write(string s)
    {
        Trace?.Invoke("> " + string.Join(' ', s.Split(' ').Take(2)));
        try { _stream?.Write(Encoding.UTF8.GetBytes(s + "\n")); } catch (Exception e) when (e is IOException or ObjectDisposedException) { }
    }

    async Task EndProcessAsync()
    {
        if (_pid == 0) return;   // nothing started, so the record of an earlier process must stay
        for (int i = 0; i < 60 && _pid != 0 && Exists(_pid); i++) await Task.Delay(50).ConfigureAwait(false);
        if (_pid != 0 && Exists(_pid)) Kill(_pid);
        AppData.Save("running.json", new RunningProcess());
    }

    public sealed class RunningProcess { public int Pid { get; set; } public int Port { get; set; } }

    /// <summary>Ends an openvpn.exe that this app started and left behind, for example after a crash.</summary>
    public static bool EndLeftover()
    {
        ProfileChange.DeleteCopies(); Backup.DeleteLeftover();
        var r = AppData.Load<RunningProcess>("running.json");
        if (r.Pid == 0) return false;
        bool ours = TcpOwner.Of(r.Port) == r.Pid && Process.GetProcessesByName("openvpn").Any(p => p.Id == r.Pid);
        if (ours && !Kill(r.Pid)) return false;   // keep the record and try again at the next start
        AppData.Save("running.json", new RunningProcess());
        return ours;
    }

    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool TerminateProcess(IntPtr process, uint code);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    /// <summary>Process.Kill asks for more rights than Windows gives for a process that the service started.</summary>
    static bool Kill(int pid)
    {
        if (!Exists(pid)) return true;
        IntPtr h = OpenProcess(1, false, pid);   // 1: the right to end it, nothing else
        if (h == IntPtr.Zero) return false;
        try { return TerminateProcess(h, 1); } finally { CloseHandle(h); }
    }

    static bool Exists(int pid) => Process.GetProcessesByName("openvpn").Any(p => p.Id == pid);
    static int FreePort() { using var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); return ((IPEndPoint)l.LocalEndpoint).Port; }
    /// <summary>A line end in a value would start a second command.</summary>
    static string Quote(string s) => "\"" + new string(s.Where(c => !char.IsControl(c)).ToArray()).Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    static string B64(string s) => Convert.ToBase64String(Encoding.UTF8.GetBytes(s));

    static string? ReadLogError(Profile p)
    {
        try
        {
            using var s = new FileStream(LogFile(p), FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            string? line = new StreamReader(s).ReadToEnd().Split('\n').LastOrDefault(l => l.Contains("rror") || l.Contains("AUTH_FAILED") || l.Contains("Cannot"));
            return line is null ? null : Explain(line);
        }
        catch (IOException) { return null; }
    }

    static string Explain(string m)
    {
        m = m.Trim();
        if (m.Length > 20 && m[4] == '-' && m[10] == ' ') m = m[20..];   // the time in front of a log line
        if (m.Contains("Options error")) return L.T("The profile has an error: {0}", m[(m.IndexOf("Options error") + 14)..].Trim());
        if (m.Contains("RESOLVE")) return L.T("The server name was not found. Check your internet connection.");
        return m;
    }
}

/// <summary>Finds which other process uses a local TCP port.</summary>
static class TcpOwner
{
    [DllImport("iphlpapi.dll")]
    static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool order, int family, int tableClass, uint reserved);

    public static int Of(int port)
    {
        int size = 0;
        GetExtendedTcpTable(IntPtr.Zero, ref size, false, 2, 5, 0);
        for (int attempt = 0; attempt < 4; attempt++)
        {
            size += 1024;
            IntPtr mem = Marshal.AllocHGlobal(size);
            try
            {
                if (GetExtendedTcpTable(mem, ref size, false, 2, 5, 0) != 0) continue;
                int rows = Marshal.ReadInt32(mem);
                for (int i = 0; i < rows; i++)   // row: state, address, port, remote address, remote port, process
                {
                    IntPtr row = mem + 4 + i * 24;
                    int p = Marshal.ReadInt32(row + 8);
                    if (((p & 0xff) << 8 | (p >> 8) & 0xff) == port && Marshal.ReadInt32(row + 20) is var pid && pid != 0 && pid != Environment.ProcessId) return pid;
                }
                return 0;
            }
            finally { Marshal.FreeHGlobal(mem); }
        }
        return 0;
    }
}
