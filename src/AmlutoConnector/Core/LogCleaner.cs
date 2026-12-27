using System.Text.RegularExpressions;

namespace AmlutoConnector.Core;

/// <summary>Removes addresses, server names, user names and the user's folder from a log before the user shares it.</summary>
public static partial class LogCleaner
{
    [GeneratedRegex(@"\b\d{1,3}(\.\d{1,3}){3}\b")] private static partial Regex V4();
    [GeneratedRegex(@"(?<![\w:])(?:[0-9a-fA-F]{1,4}:){3,7}[0-9a-fA-F]{0,4}|(?<![\w:])(?:[0-9a-fA-F]{1,4}:){1,6}:(?:[0-9a-fA-F]{1,4}:?)*")] private static partial Regex V6();
    [GeneratedRegex(@"(?m)^\s*(?:--)?(?:setenv\s+opt\s+)?remote\s+(\S+)")] private static partial Regex Remote();

    [GeneratedRegex(@"(?m)(VERIFY [A-Z0-9 ]+: depth=\d+, ).*$")] private static partial Regex Certificate();
    [GeneratedRegex(@"\bCN\s*=\s*[^,/\r\n]+")] private static partial Regex CommonName();
    [GeneratedRegex(@"\[[^\]\r\n]+\](?= Peer Connection Initiated)")] private static partial Regex Peer();
    [GeneratedRegex(@"(?i)(dhcp-option (?:DOMAIN|DOMAIN-SEARCH|ADAPTER_DOMAIN_SUFFIX) )[^,'\s]+")] private static partial Regex Domain();

    /// <param name="host">The server that the user typed in place of the one in the profile.</param>
    public static string Clean(string log, string profile, string user, string? host = null)
    {
        log = Certificate().Replace(log, m => m.Groups[1].Value + "[certificate]"); log = CommonName().Replace(log, "CN=[name]"); log = Peer().Replace(log, "[name]"); log = Domain().Replace(log, m => m.Groups[1].Value + "[domain]");
        if (!string.IsNullOrEmpty(host)) log = log.Replace(host, "[server]", StringComparison.OrdinalIgnoreCase);
        log = V4().Replace(log, "[address]"); log = V6().Replace(log, "[address]");
        foreach (Match m in Remote().Matches(profile)) log = log.Replace(m.Groups[1].Value.Trim('"', '\'') is { Length: > 0 } name ? name : "\0", "[server]", StringComparison.OrdinalIgnoreCase);
        log = log.Replace(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "[user folder]", StringComparison.OrdinalIgnoreCase);
        return user.Length > 0 ? Regex.Replace(log, $@"\b{Regex.Escape(user)}\b", "[user]", RegexOptions.IgnoreCase) : log;
    }
}
