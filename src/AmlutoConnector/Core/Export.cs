using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace AmlutoConnector.Core;

/// <summary>Sorts the history and the log, and makes the text that the user copies or saves.</summary>
public static partial class Export
{
    /// <summary>The history of one profile for the last 30 days.</summary>
    public static List<HistoryEntry> Entries(History h, string profileId, bool oldestFirst)
    {
        var e = h.Entries.Where(x => x.ProfileId == profileId && x.StartUtc >= DateTime.UtcNow.AddDays(-30));
        return (oldestFirst ? e.OrderBy(x => x.StartUtc) : e.OrderByDescending(x => x.StartUtc)).ToList();
    }

    /// <summary>A table: commas for a file, tabs for the clipboard, so that it pastes into cells.</summary>
    public static string Table(IEnumerable<HistoryEntry> entries, char separator)
    {
        var s = new StringBuilder().AppendJoin(separator, "Start", "Duration", "Bytes down", "Bytes up").Append("\r\n");
        foreach (var e in entries)
            s.AppendJoin(separator, e.StartUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), Length(e.Seconds), e.BytesIn, e.BytesOut).Append("\r\n");
        return s.ToString();
    }

    public static string Length(long seconds) => $"{seconds / 3600:00}:{seconds / 60 % 60:00}:{seconds % 60:00}";

    [GeneratedRegex(@"^\d{4}-\d\d-\d\d \d\d:\d\d:\d\d")] private static partial Regex Stamp();

    /// <summary>OpenVPN writes the oldest line first. A line without a time belongs to the line before it.</summary>
    public static string NewestFirst(string log)
    {
        var parts = new List<string>();
        foreach (string line in log.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n'))
            if (parts.Count == 0 || Stamp().IsMatch(line)) parts.Add(line); else parts[^1] += "\r\n" + line;
        parts.Reverse();
        return string.Join("\r\n", parts) + "\r\n";
    }

    public static string FileName(string profile, string what, string ending) =>
        string.Concat($"{profile} {what} {DateTime.Now:yyyy-MM-dd}".Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c)) + ending;
}
