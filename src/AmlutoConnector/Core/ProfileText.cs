namespace AmlutoConnector.Core;

public enum CodeMode { None, Joined, Separate }

/// <summary>Reads what the app needs to know from the text of a profile. OpenVPN itself does the full check.</summary>
public sealed class ProfileText
{
    static readonly HashSet<string> CanRunPrograms = new(StringComparer.Ordinal)
    {
        "up", "down", "route-up", "route-pre-down", "ipchange", "tls-verify", "auth-user-pass-verify",
        "client-connect", "client-disconnect", "learn-address", "tls-crypt-v2-verify", "client-crresponse",
        "plugin", "engine", "providers", "pkcs11-providers", "iproute", "dns-updown", "config", "win-sys",
        // These write a file at any place that the user can write to, or change what a relative path means.
        "status", "writepid", "replay-persist", "log", "log-append", "cd", "tmp-dir",
    };
    static readonly HashSet<string> UsesFile = new(StringComparer.Ordinal)
    { "ca", "cert", "key", "pkcs12", "tls-auth", "tls-crypt", "tls-crypt-v2", "extra-certs", "crl-verify", "dh", "secret", "auth-user-pass" };

    public bool NeedsUser { get; private set; }
    public CodeMode Code { get; private set; }
    public string? CodeText { get; private set; }
    public bool MaySavePassword { get; private set; } = true;
    public List<string> Warnings { get; } = [];
    public List<string> Files { get; } = [];
    /// <summary>Windows contacts another computer, and can send a sign-in hash to it, when a program only looks for such a file.</summary>
    public static bool IsNetworkPath(string f) => f.Length > 1 && f[0] is '/' or '\\' && f[1] is '/' or '\\';
    /// <summary>How much detail the profile wants in the log.</summary>
    public int? Verb { get; private set; }
    /// <summary>The profile names a file with a user name and password.</summary>
    public bool HasPasswordFile { get; private set; }
    public bool HasRemote => Server is not null;
    /// <summary>The first server that the profile names.</summary>
    public string? Server { get; private set; }
    int? _port, _defaultPort;
    public int Port => _port ?? _defaultPort ?? 1194;

    // The app must see exactly the blocks that OpenVPN sees. If not, a profile can hide a command from the warning.
    /// <summary>OpenVPN reads a profile in pieces of 255 bytes, so what a longer line means is not certain.</summary>
    const int MaxLine = 250;
    internal static readonly char[] Blank = [' ', '\t', '\r', '\n', '\v', '\f'];
    /// <summary>The name of the block that this line opens. As in OpenVPN, the tag is the only word, and a comment can follow.</summary>
    internal static string? Opens(string line) => line.Length > 1 && line[0] is '<' or '"' or '\'' && Words(line) is [{ Length: > 1 } w] && w[0] == '<' && w[^1] == '>' ? w[1..^1] : null;
    /// <summary>As in OpenVPN, anything can follow the closing tag.</summary>
    internal static bool Closes(string line, string block) => line.StartsWith($"</{block}>", StringComparison.Ordinal);

    public static ProfileText Parse(string text)
    {
        var p = new ProfileText();
        string? block = null;
        foreach (string raw in text.TrimStart('\uFEFF').Split('\n'))
        {
            string line = raw.Trim(Blank);
            if (raw.Contains('\0') || System.Text.Encoding.UTF8.GetByteCount(raw) > MaxLine) p.Warnings.Add(L.T("(a line that is too long to check: {0}\u2026)", new string(line.Where(c => !char.IsControl(c)).Take(40).ToArray())));
            if (block is not null)
            {
                if (Closes(line, block)) block = null;
                else if (block == "connection") p.Line(line);
                continue;
            }
            if (Opens(line) is { } tag) { block = tag; continue; }
            p.Line(line);
        }
        return p;
    }

    void Line(string line)
    {
        List<string> w = Words(line);
        if (w.Count == 0) return;
        string name = w[0].StartsWith("--") ? w[0][2..] : w[0];
        // "setenv opt X" is the same as "X" for a client that knows X
        if (name == "setenv" && w.Count > 2 && w[1] == "opt") { w.RemoveRange(0, 2); name = w[0]; }
        switch (name)
        {
            case "remote":
                if (Server is null && w.Count > 2 && int.TryParse(w[2], out int port)) _port = port;
                Server ??= w.Count > 1 ? w[1] : ""; break;
            case "port" or "rport" when w.Count > 1 && int.TryParse(w[1], out int other): _defaultPort = other; break;
            case "verb" when w.Count > 1 && int.TryParse(w[1], out int verb): Verb = verb; break;
            case "auth-user-pass": NeedsUser = true; HasPasswordFile |= w.Count > 1 && w[1] != "[inline]"; break;
            case "static-challenge":
                CodeText = w.Count > 1 ? w[1] : null;
                Code = w.Count > 3 && w[3] == "concat" ? CodeMode.Joined : CodeMode.Separate;
                break;
            case "setenv" when w.Count > 2 && w[1] == "ALLOW_PASSWORD_SAVE" && w[2] == "0": MaySavePassword = false; break;
            case "script-security" when w.Count > 1 && int.TryParse(w[1], out int n) && n > 1: Warnings.Add(line); break;
        }
        if (CanRunPrograms.Contains(name)) Warnings.Add(line);
        if (UsesFile.Contains(name) && w.Count > 1 && w[1] != "[inline]") Files.Add(w[1]);
    }

    /// <summary>Splits a line in the way OpenVPN does: quotes, backslash, and comments that start with # or ;</summary>
    public static List<string> Words(string line)
    {
        var words = new List<string>(); var now = new System.Text.StringBuilder(); bool inWord = false; char quote = '\0';
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '\\' && quote != '\'' && i + 1 < line.Length) { now.Append(line[++i]); inWord = true; }
            else if (quote != '\0') { if (c == quote) quote = '\0'; else now.Append(c); }
            else if (c is '"' or '\'') { quote = c; inWord = true; }
            else if (Blank.Contains(c)) { if (inWord) { words.Add(now.ToString()); now.Clear(); inWord = false; } }
            else if (!inWord && c is '#' or ';' && !inWord) break;
            else { now.Append(c); inWord = true; }
        }
        if (inWord) words.Add(now.ToString());
        return words;
    }
}
