using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace AmlutoConnector.Core;

public enum Traffic { AsProfile, All, VpnOnly }

/// <summary>
/// What the user changed for a profile: the server and the traffic. The profile file itself stays as it is. OpenVPN has no
/// option that cancels "redirect-gateway" or "remote", so the app gives it a changed copy, which exists only while OpenVPN reads it.
/// </summary>
public sealed partial record ProfileChange(Traffic Traffic = Traffic.AsProfile, string? Host = null, int? Port = null)
{
    public bool IsEmpty => Traffic == Traffic.AsProfile && Host is null && Port is null;

    [GeneratedRegex(@"^(?=.{1,253}$)[A-Za-z0-9_]([A-Za-z0-9_-]{0,61}[A-Za-z0-9])?(\.[A-Za-z0-9_]([A-Za-z0-9_-]{0,61}[A-Za-z0-9])?)*$")] private static partial Regex HostName();
    /// <summary>Only a host name or an address passes, so a value can never bring another OpenVPN option.</summary>
    public static bool IsHost(string s) => HostName().IsMatch(s) && (!s.All(c => c is '.' or >= '0' and <= '9') || s.Count(c => c == '.') == 3 && IPAddress.TryParse(s, out _))
        || s.Contains(':') && s.All(c => c is ':' or '.' || char.IsAsciiHexDigit(c)) && IPAddress.TryParse(s, out _);
    public static bool IsPort(int n) => n is > 0 and < 65536;
    /// <summary>A change from a file, for example a backup, without the values that are not safe.</summary>
    public ProfileChange Safe() => new(Enum.IsDefined(Traffic) ? Traffic : Traffic.AsProfile, Host is not null && IsHost(Host) ? Host : null, Port is { } p && IsPort(p) ? p : null);

    /// <summary>Works on bytes as they are, so names and paths in any encoding stay the same.</summary>
    public byte[] Apply(byte[] profile) => Encoding.Latin1.GetBytes(Apply(Encoding.Latin1.GetString(profile)));

    public string Apply(string text)
    {
        var now = Safe(); var result = new StringBuilder(); string? block = null; bool redirects = false;
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim(ProfileText.Blank), put = raw.TrimEnd('\r');
            if (block is not null)
            {
                if (ProfileText.Closes(line, block)) block = null; else if (block == "connection") put = One(put, line);
            }
            else if (ProfileText.Opens(line) is { } tag) block = tag;
            else put = One(put, line);
            result.Append(put).Append('\n');
        }
        if (now.Traffic == Traffic.All && !redirects) result.Append("redirect-gateway def1\n");
        // The server can send the same options after the connection.
        if (now.Traffic == Traffic.VpnOnly)
            foreach (string s in new[] { "redirect-gateway", "route 0.0.0.0 ", "route 128.0.0.0 128.0.0.0", "route-ipv6 ::/", "route-ipv6 2000::/3", "route-ipv6 8000::/1" }) result.Append($"pull-filter ignore \"{s}\"\n");
        return result.ToString();

        string One(string original, string line)
        {
            var w = ProfileText.Words(line); if (w.Count == 0) return original;
            if (w[0].StartsWith("--")) w[0] = w[0][2..];
            if (w[0] == "setenv" && w.Count > 2 && w[1] == "opt") w.RemoveRange(0, 2);
            switch (w[0])
            {
                case "redirect-gateway":
                    redirects = true; return now.Traffic == Traffic.VpnOnly ? "" : original;
                case "route" or "route-ipv6" when now.Traffic == Traffic.VpnOnly && w.Count > 1 && (w[1] is "0.0.0.0" or "2000::/3" or "8000::/1" || w[1].StartsWith("::/") || w[1] == "128.0.0.0" && w.Count > 2 && w[2] == "128.0.0.0"):
                    return "";
                case "remote" when w.Count > 1 && (now.Host ?? (object?)now.Port) is not null:
                    if (now.Host is not null) w[1] = now.Host;
                    if (now.Port is { } n) { if (w.Count > 2) w[2] = n.ToString(); else w.Add(n.ToString()); }
                    return string.Join(' ', w.Select((x, i) => i == 0 ? x : "\"" + x.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""));
                default: return original;
            }
        }
    }

    static string Folder => Path.Combine(AppData.Folder, "run");
    /// <summary>The copy has the keys of the profile, so only this user can open the folder.</summary>
    /// <param name="again">The name of an earlier copy, when openvpn.exe reads that file again.</param>
    public string WriteCopy(Profile p, string? again = null)
    {
        Directory.CreateDirectory(Folder); ProfileStore.LimitAccess(Folder);
        string file = again ?? Path.Combine(Folder, Guid.NewGuid().ToString("N") + ".ovpn");
        File.WriteAllBytes(file, Apply(File.ReadAllBytes(p.Path))); return file;
    }
    /// <summary>Removes copies that a crash left.</summary>
    public static void DeleteCopies()
    {
        try { if (Directory.Exists(Folder)) foreach (string f in Directory.GetFiles(Folder, "*.ovpn")) File.Delete(f); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
