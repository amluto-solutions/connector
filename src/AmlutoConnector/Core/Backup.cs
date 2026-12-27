using System.IO;
using System.IO.Compression;
using System.Text.Json;

namespace AmlutoConnector.Core;

/// <summary>One profile in a backup. There is no password here: Windows locks it to one user on one PC.</summary>
public sealed record BackupProfile(string File, string? Name, string? UserName, bool SaveUser, bool AutoConnect, ProfileChange? Change = null);
public sealed record BackupSettings(string Theme, bool OnTop, bool CheckForUpdates, int MessageSeconds = 5);
public sealed record BackupInfo(int Format, DateTime CreatedUtc, BackupSettings Settings, List<BackupProfile> Profiles);

/// <summary>Puts profiles with their key files into a zip, and reads such a zip safely.</summary>
public static class Backup
{
    const string InfoName = "backup.json";
    const int MaxFiles = 2000; const long MaxFile = 4 << 20, MaxAll = 64 << 20;
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>The key files next to the profile, and those that a zip cannot hold.</summary>
    public static (List<string> Inside, List<string> Outside) KeyFiles(Profile p)
    {
        string dir = Path.GetDirectoryName(Path.GetFullPath(p.Path))!; var inside = new List<string>(); var outside = new List<string>();
        foreach (string f in p.Text.Files.Distinct())
        {
            string full = Path.GetFullPath(Path.Combine(dir, f));
            (!Path.IsPathRooted(f) && full.StartsWith(dir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && File.Exists(full) ? inside : outside).Add(f);
        }
        return (inside, outside);
    }

    public static void ExportOne(Profile p, string target)
    {
        if (!target.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) { File.WriteAllBytes(target, File.ReadAllBytes(p.Path)); return; }
        Write(target, zip => Put(zip, p, ""));
    }

    public static void ExportAll(IReadOnlyList<Profile> profiles, Settings s, string target) => Write(target, zip =>
    {
        var list = new List<BackupProfile>();
        for (int i = 0; i < profiles.Count; i++)
        {
            Profile p = profiles[i]; ProfileSettings mine = s.For(p.Id);
            list.Add(new(Put(zip, p, $"profiles/{i + 1:000}/"), mine.Name, mine.UserName, mine.SaveUser, s.AutoConnectId == p.Id, mine.Change));
        }
        using var w = zip.CreateEntry(InfoName).Open();
        JsonSerializer.Serialize(w, new BackupInfo(1, DateTime.UtcNow, new(s.Theme, s.OnTop, s.CheckForUpdates, s.MessageSeconds), list), Json);
    });

    static void Write(string target, Action<ZipArchive> fill)
    {
        using var m = new MemoryStream();   // a failure never leaves half a file
        using (var zip = new ZipArchive(m, ZipArchiveMode.Create, true)) fill(zip);
        File.WriteAllBytes(target, m.ToArray());
    }

    static string Put(ZipArchive zip, Profile p, string folder)
    {
        string name = folder + Path.GetFileName(p.Path), dir = Path.GetDirectoryName(p.Path)!;
        Add(name, p.Path); foreach (string f in KeyFiles(p).Inside) Add(folder + f.Replace('\\', '/'), Path.Combine(dir, f));
        return name;
        void Add(string to, string from) { using var w = zip.CreateEntry(to).Open(); w.Write(File.ReadAllBytes(from)); }
    }

    /// <summary>A folder for the time of one import. It holds keys, so it is not in the shared temp folder.</summary>
    public static string NewFolder() { string f = Path.Combine(AppData.Folder, "import-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(f); ProfileStore.LimitAccess(f); return f; }
    /// <summary>Removes such folders that a crash left.</summary>
    public static void DeleteLeftover()
    {
        try { if (Directory.Exists(AppData.Folder)) foreach (string f in Directory.GetDirectories(AppData.Folder, "import-*")) if (Guid.TryParseExact(Path.GetFileName(f)[7..], "N", out _)) Directory.Delete(f, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Unpacks into an empty folder and gives the profiles in their order. The zip can come from anywhere, so nothing in it is trusted.</summary>
    public static (List<string> Files, BackupInfo? Info) Unpack(string source, string folder)
    {
        string root = Path.GetFullPath(folder) + Path.DirectorySeparatorChar; long total = 0; var files = new List<string>();
        using var zip = ZipFile.OpenRead(source);
        if (zip.Entries.Count > MaxFiles) throw new InvalidDataException(L.T("This zip has too many files. It is not a backup of this app."));
        foreach (var e in zip.Entries)
        {
            if (e.FullName.EndsWith('/') || e.FullName.EndsWith('\\')) continue;
            string[] parts = e.FullName.Split('/', '\\'); bool bad = parts.Any(x => x is "" or "." or ".." || x.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0);
            string full = bad ? "" : Path.GetFullPath(Path.Combine(root, Path.Combine(parts)));
            if (bad || !full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(L.T("The zip has a file with a path that is not safe: {0}", new string(e.FullName.Where(c => !char.IsControl(c)).ToArray())));
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            using var r = e.Open(); using var w = new FileStream(full, FileMode.CreateNew);
            var buffer = new byte[81920]; long size = 0;   // the size that a zip states can be false, so count
            for (int n; (n = r.Read(buffer)) > 0;) { size += n; total += n; if (size > MaxFile || total > MaxAll) throw new InvalidDataException(L.T("The zip is too large. It is not a backup of this app.")); w.Write(buffer, 0, n); }
            if (full.EndsWith(".ovpn", StringComparison.OrdinalIgnoreCase)) files.Add(full);
        }
        if (files.Count == 0) throw new InvalidDataException(L.T("There is no VPN profile in this zip."));
        BackupInfo? info = null; string about = Path.Combine(root, InfoName);
        if (File.Exists(about)) try { info = JsonSerializer.Deserialize<BackupInfo>(File.ReadAllText(about)); } catch (JsonException) { }
        if (info?.Settings is null || info.Profiles is null || info.Profiles.Any(p => p?.File is null)) info = null;
        if (info?.Format > 1) throw new InvalidDataException(L.T("A newer version of this app made this backup. Update the app first."));
        files.Sort(StringComparer.OrdinalIgnoreCase);
        return (files, info);
    }
}
