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
    /// <summary>OpenVPN refused, because an administrator must allow this Windows user first.</summary>
    public bool NeedsApproval { get; private set; }
    public SignInRequest? Request { get; private set; }
    public DateTime? ConnectedSince { get; private set; }
    public string? TunnelAddress { get; private set; }
    /// <summary>The server that the user typed in place of the one in the profile.</summary>
    public string? Server { get; private set; }
    ProfileChange? _change; string? _copy, _copyName;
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
    /// <summary>For tests: true loses a line from OpenVPN.</summary>
    public Func<string, bool>? Lose { get; set; }
    bool _begun;

    void Set(VpnState s) { State = s; Changed?.Invoke(); }

    public static string LogFile(Profile p) => Path.Combine(AppData.LogFolder, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(p.Id + p.Hash)))[..12] + ".log");

    /// <summary>Runs the connection until it ends. Never throws; the result is in <see cref="State"/>.</summary>
    public async Task RunAsync(Profile profile, bool commandsAccepted, ProfileChange? change = null)
    {
        _profile = profile; _change = change is { IsEmpty: false } ? change : null; Server = _change?.Host;
        NetworkChange.NetworkAddressChanged += OnNetwork;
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
        NetworkChange.NetworkAddressChanged -= OnNetwork;
        await EndProcessAsync().ConfigureAwait(false); DropCopy();
        Request = null; Error = _stop ? null : _error ?? ReadLogError(profile) ?? L.T("The connection ended.");
        Set(Error is null ? VpnState.Off : VpnState.Failed);
    }

    async Task RunCoreAsync(Profile profile, bool commandsAccepted)
    {
        Directory.CreateDirectory(AppData.LogFolder);
        string log = LogFile(profile); File.WriteAllText(log, "");
        if (_change is not null) _copy = _copyName = _change.WriteCopy(profile);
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
            long code = Convert.ToInt64(reply[0].Trim(), 16);
            if (UserApproval.IsNeeded(code, string.Join(' ', reply)))
            {
                NeedsApproval = true;
                throw new InvalidOperationException(L.T("OpenVPN does not let this Windows user start this profile. An administrator must allow it one time."));
            }
            if (code != 0)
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

    /// <summary>
    /// OpenVPN waits at the start and says so with >HOLD. In a rare case that line did not come, and both sides waited with no end.
    /// A release before the wait is safe: OpenVPN then does not wait at all.
    /// </summary>
    async Task BeginAnywayAsync()
    {
        await Task.Delay(2000).ConfigureAwait(false);
        if (_begun || _stop || State != VpnState.Connecting) return;
        DropCopy(); Send("hold release");
    }

    void Handle(string line)
    {
        if (Lose?.Invoke(line) == true) return;
        if (line.StartsWith(">HOLD:") || line.StartsWith(">STATE:") || line.StartsWith(">PASSWORD:")) _begun = true;
        if (!line.StartsWith(">BYTECOUNT")) Trace?.Invoke("< " + line);
        if (line.Contains("SUCCESS: password is correct")) { Send("state on"); Send("bytecount 1"); if (_stop) Send("signal SIGTERM"); _ = BeginAnywayAsync(); }
        else if (line.StartsWith("ERROR: signal 'SIGHUP'")) { _renew = true; Next(); }
        else if (line.StartsWith("SUCCESS:") || line.StartsWith("ERROR:")) Next();
        // Once for each >HOLD only. A second release can cancel the sign-in request that follows.
        else if (line.StartsWith(">HOLD:")) 
        {
            DropCopy(); if (!line.Contains("Waiting")) return;
            // With "persist-tun", OpenVPN keeps the tunnel. When the server then gives other options, the fast Windows driver cannot open it
            // again, and OpenVPN starts again after the sign-in: the new code is lost. So first the tunnel goes, with a restart before any
            // sign-in is sent. The restart must not come while OpenVPN waits for an answer: it then ends with an error.
            bool first = _codeUsed && _tunnel; if (first) _renew = true;
            // OpenVPN keeps the sign-in and sends it again after a drop. A server refuses a used code, and can then block the next good
            // one for too many tries. So OpenVPN must forget it, and asks for a new code. A session token of the server is not part of this.
            else if (_codeUsed) { _codeUsed = false; Send("forget-passwords"); }
            Release(line, first);
        }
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
    async void Release(string line, bool now)
    {
        // The first new try keeps the tunnel, and no traffic goes around it. When that try fails, the old routes can be the cause.
        if (State == VpnState.Reconnecting && !_refused && ++_tries == 2) _renew = true;
        _ = int.TryParse(line[(line.LastIndexOf(':') + 1)..], out int seconds);
        if (seconds > 0 && !_refused && !now)
        {
            using var wait = new CancellationTokenSource(); _wait = wait;
            try { await Task.Delay(TimeSpan.FromSeconds(Math.Min(seconds, 15)), wait.Token).ConfigureAwait(false); } catch (OperationCanceledException) { }
            _wait = null;
        }
        if (!_stop) Send("hold release");
    }

    Profile _profile = null!; int _tries, _networkEvents; volatile bool _renew; bool _oldAnswer, _codeSent, _codeUsed, _tunnel; volatile bool _signingIn; DateTime _connectedAt; string? _path; volatile CancellationTokenSource? _wait;

    /// <summary>
    /// Starts OpenVPN's work again in the same process. With "persist-tun" in the profile, a normal new try keeps the routes and the
    /// DNS server of the VPN. On another network these lead nowhere, so no try can reach the server. This signal removes them.
    /// OpenVPN then reads the profile again, so a changed copy must be there until the next hold.
    /// OpenVPN ignores the signal while it waits in a hold. Then <see cref="_renew"/> sends it directly after the hold.
    /// </summary>
    void Restart()
    {
        if (_stop) return;
        _renew = false;
        if (_change is not null) try { _copy = _change.WriteCopy(_profile, _copyName); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _error = e.Message; Send("signal SIGTERM"); return; }
        Send("signal SIGHUP");
    }

    /// <summary>For tests: the network adapter and router that lead to an address.</summary>
    public Func<string?, string?> PathTo { get; set; } = NetworkPath.To;

    async void OnNetwork(object? s, EventArgs e) => await NetworkChangedAsync().ConfigureAwait(false);

    /// <summary>OpenVPN itself needs up to some minutes to see that the network changed.</summary>
    public async Task NetworkChangedAsync()
    {
        // Windows tells each small step of a change. Only the last one counts.
        int mine = Interlocked.Increment(ref _networkEvents);
        await Task.Delay(1500).ConfigureAwait(false);
        // A new start during a sign-in would waste the code. If the network is really away, the sign-in fails by itself.
        for (int i = 0; i < 40 && _signingIn; i++) await Task.Delay(250).ConfigureAwait(false);
        // After sleep, the router can be away for a moment while Windows renews the address.
        string? now = PathTo(RemoteAddress);
        for (int i = 0; i < 10 && now is null && State == VpnState.Connected && mine == _networkEvents && !_stop; i++) { await Task.Delay(500).ConfigureAwait(false); now = PathTo(RemoteAddress); }
        if (mine != _networkEvents || _stop || State is not (VpnState.Connected or VpnState.Reconnecting)) return;
        // A second adapter, such as a cable next to the Wi-Fi, is no reason to drop a VPN that works.
        if (State == VpnState.Connected ? _path is null || NetworkPath.IsThere(_path, now) : now is null || now == _path) return;
        _path = now; Trace?.Invoke("network changed");
        if (_wait is { } w) try { _renew = true; w.Cancel(); return; } catch (ObjectDisposedException) { }
        if (State == VpnState.Connected) Set(VpnState.Reconnecting);
        Restart();
    }

    void OnState(string[] f)
    {
        string name = f[1], detail = f.Length > 2 ? f[2] : "";
        if (_stop) return;
        if (name == "CONNECTED")
        {
            _signingIn = false; _tunnel = true; _connectedAt = DateTime.UtcNow; _refused = false; _wasConnected = true; _oldAnswer = true; _tries = 0; _renew = false; Request = null; ConnectedSince ??= DateTime.UtcNow;
            string? Field(int i) => f.Length > i && f[i] != "" ? f[i] : null;
            TunnelAddress = Field(3); RemoteAddress = Field(4); RemotePort = Field(5); LocalAddress = Field(6); TunnelAddress6 = Field(8);
            Error = detail == "ERROR" ? L.T("Connected, but Windows did not accept all network routes. Some addresses may not work.") : null;
            _path = PathTo(RemoteAddress); Set(VpnState.Connected);
        }
        else if (name == "AUTH") _codeUsed = _codeSent;
        else if (name == "RECONNECTING")
        {
            _signingIn = false; if (detail == "SIGHUP") _tunnel = false;
            if (detail == "auth-failure") _refused = true;
            Set(_wasConnected ? VpnState.Reconnecting : VpnState.Connecting);
        }
        else if (_renew && name is ("RESOLVE" or "TCP_CONNECT" or "WAIT")) Restart();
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
        // OpenVPN first tries the sign-in from before the drop. A server refuses a used code, but the user made no mistake.
        Request = new(what == "Private Key", mode, codeText, _refused && !(_oldAnswer && mode != CodeMode.None));
        Set(VpnState.NeedsSignIn);
    }

    /// <summary>Answers the current request. The code is used once and not kept.</summary>
    public void SignIn(string user, string password, string code)
    {
        if (Request is not { } r) return;
        Request = null; _refused = _oldAnswer = false; _signingIn = true; if (!r.KeyPassword) _codeSent = r.Code != CodeMode.None;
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

    /// <summary>Connects again at once, for example after sleep, without the wait for a time-out.
    /// Windows can tell about one wake two times. A connection from after the wake is good, and a new start would waste its code.</summary>
    public void Reconnect() { if (State == VpnState.Connected && !_stop && DateTime.UtcNow - _connectedAt > TimeSpan.FromSeconds(10)) Restart(); }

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

/// <summary>Which network adapter and router lead to an address.</summary>
static class NetworkPath
{
    [DllImport("iphlpapi.dll")] static extern uint GetBestInterfaceEx(byte[] address, out int index);

    public static string? To(string? address)
    {
        if (!IPAddress.TryParse(address, out var ip)) return null;
        var a = new IPEndPoint(ip, 0).Serialize(); var bytes = new byte[a.Size]; for (int i = 0; i < bytes.Length; i++) bytes[i] = a[i];
        try { return GetBestInterfaceEx(bytes, out int index) != 0 ? null : Adapters(ip.AddressFamily).FirstOrDefault(x => x.Index == index).Path; }
        catch (NetworkInformationException) { return null; }
    }

    /// <summary>True when the path still works, also if Windows now prefers another one.</summary>
    public static bool IsThere(string path, string? now)
    {
        try { return path == now || Adapters(AddressFamily.InterNetwork).Concat(Adapters(AddressFamily.InterNetworkV6)).Any(x => x.Path == path); }
        catch (NetworkInformationException) { return true; }
    }

    static IEnumerable<(int Index, string? Path)> Adapters(AddressFamily family)
    {
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (n.OperationalStatus != OperationalStatus.Up) continue;
            var p = n.GetIPProperties(); int index;
            try { index = family == AddressFamily.InterNetwork ? p.GetIPv4Properties().Index : p.GetIPv6Properties().Index; } catch (NetworkInformationException) { continue; }
            string routers = string.Join(",", p.GatewayAddresses.Select(g => g.Address).Where(g => g.AddressFamily == family).Select(g => g.ToString()).Order());
            // The own address is part of it: two networks can have routers with the same address.
            string own = string.Join(",", p.UnicastAddresses.Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork).Select(u => u.Address.ToString()).Order());
            if (routers != "") yield return (index, $"{n.Id} {routers} {own}");
        }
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
