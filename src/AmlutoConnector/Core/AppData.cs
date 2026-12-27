using System.IO;
using System.Text.Json;

namespace AmlutoConnector.Core;

/// <summary>Where the app keeps its own files, and how it reads and writes them.</summary>
public static class AppData
{
    public static string Folder { get; } =
        Environment.GetEnvironmentVariable("AMLUTO_CONNECTOR_DATA")
        ?? Host.DataFolder;

    public static string LogFolder => Path.Combine(Folder, "logs");

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static T Load<T>(string name) where T : new()
    {
        try { return JsonSerializer.Deserialize<T>(File.ReadAllText(Path.Combine(Folder, name))) ?? new T(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new T(); }
    }

    public static void Save<T>(string name, T value)
    {
        Directory.CreateDirectory(Folder);
        string path = Path.Combine(Folder, name), temp = path + ".new";
        File.WriteAllText(temp, JsonSerializer.Serialize(value, Json));
        File.Move(temp, path, overwrite: true);   // a crash never leaves half a file
    }

    public static void DeleteOldLogs()
    {
        if (!Directory.Exists(LogFolder)) return;
        foreach (string f in Directory.EnumerateFiles(LogFolder, "*.log"))
            try { if (File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddDays(-14)) File.Delete(f); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

public sealed class Settings
{
    public bool SetupDone { get; set; }
    public bool StartWithWindows { get; set; } = true;
    public bool CheckForUpdates { get; set; } = true;
    public DateTime LastUpdateCheck { get; set; }
    public string Theme { get; set; } = "system";
    /// <summary>"system" is the language of Windows; else a code from L.All.</summary>
    public string Language { get; set; } = "system";
    public string? AutoConnectId { get; set; }
    public bool OnTop { get; set; }
    /// <summary>How long the small window shows a change of the connection. 0 is never.</summary>
    public int MessageSeconds { get; set; } = 5;
    public bool HistoryOldestFirst { get; set; }
    public bool LogNewestFirst { get; set; }
    public List<string> Order { get; set; } = [];
    public Dictionary<string, ProfileSettings> Profiles { get; set; } = [];

    public ProfileSettings For(string id) => Profiles.TryGetValue(id, out var p) ? p : Profiles[id] = new();
    public static Settings Load() => AppData.Load<Settings>("settings.json");
    public void Save() => AppData.Save("settings.json", this);
}

public sealed class ProfileSettings
{
    public string? Name { get; set; }
    public string? UserName { get; set; }
    public bool SaveUser { get; set; } = true;
    /// <summary>Empty until the user chooses. A password that an earlier version saved then counts as "yes".</summary>
    public bool? SavePassword { get; set; }
    /// <summary>Hash of the file when the user accepted its commands. A changed file asks again.</summary>
    public string? AcceptedCommandsHash { get; set; }
    /// <summary>The server and the traffic, if the user changed them.</summary>
    public ProfileChange? Change { get; set; }
}

public sealed record HistoryEntry(string ProfileId, DateTime StartUtc, long Seconds, long BytesIn, long BytesOut);

public sealed class History
{
    public List<HistoryEntry> Entries { get; set; } = [];
    public static History Load() => AppData.Load<History>("history.json");

    public void Add(HistoryEntry e)
    {
        Entries.Add(e);
        Entries.RemoveAll(x => x.StartUtc < DateTime.UtcNow.AddDays(-30));
        AppData.Save("history.json", this);
    }

    public void Clear() { Entries.Clear(); AppData.Save("history.json", this); }
}
