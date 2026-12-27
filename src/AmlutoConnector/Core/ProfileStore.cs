using System.IO;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using Microsoft.VisualBasic.FileIO;

namespace AmlutoConnector.Core;

public sealed record Profile(string Id, string Path, string FileName, bool CanDelete, ProfileText Text, string Hash);

/// <summary>Finds, imports and deletes profiles. They stay in OpenVPN's own folders, so OpenVPN GUI sees them too.</summary>
public sealed class ProfileStore(string systemFolder, string? userFolder = null)
{
    public string UserFolder { get; } = userFolder ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "OpenVPN", "config");

    public List<Profile> Find()
    {
        var found = new List<Profile>();
        foreach (var (folder, mine) in new[] { (UserFolder, true), (systemFolder, false) })
        {
            if (!Directory.Exists(folder)) continue;
            var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 4, IgnoreInaccessible = true };
            foreach (string f in Directory.EnumerateFiles(folder, "*.ovpn", options))
                try { found.Add(Read(f, mine)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return found;
    }

    public static Profile Read(string file, bool canDelete = false)
    {
        byte[] bytes = File.ReadAllBytes(file);
        return new(file.ToLowerInvariant(), file, Path.GetFileNameWithoutExtension(file), canDelete,
            ProfileText.Parse(System.Text.Encoding.UTF8.GetString(bytes)), Convert.ToHexString(SHA256.HashData(bytes)));
    }

    /// <summary>The profile that is exactly the same as this file, with the same key files. It does not look at the profiles in "skip".</summary>
    public Profile? FindSame(string source, HashSet<string>? skip = null)
    {
        Profile p = Read(source); string from = Path.GetDirectoryName(Path.GetFullPath(source))!;
        return Find().FirstOrDefault(x => x.Hash == p.Hash && skip?.Contains(x.Id) != true && p.Text.Files.All(f => Path.IsPathRooted(f) || Same(Path.Combine(from, f), Path.Combine(Path.GetDirectoryName(x.Path)!, f))));
        static bool Same(string a, string b) => File.Exists(a) && File.Exists(b) && File.ReadAllBytes(a).AsSpan().SequenceEqual(File.ReadAllBytes(b));
    }

    /// <summary>Copies a profile and the key files that it names into the user's OpenVPN folder.</summary>
    public Profile Import(string source)
    {
        Profile p = Read(source);
        if (!p.Text.HasRemote) throw new InvalidDataException(L.T("This file is not a VPN client profile: it names no server."));
        if (p.Text.Files.Find(ProfileText.IsNetworkPath) is { } away) throw new InvalidDataException(L.T("The profile points to a file on another computer: {0}. Copy that file next to the profile, and correct the path.", away));
        string from = Path.GetDirectoryName(Path.GetFullPath(source))!;
        var extra = new List<string>();
        foreach (string f in p.Text.Files.Distinct())
        {
            if (Path.IsPathRooted(f)) { if (!File.Exists(f)) throw new FileNotFoundException(L.T("The profile needs a file that is missing: {0}", f)); continue; }
            string full = Path.GetFullPath(Path.Combine(from, f));
            if (!full.StartsWith(from + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(L.T("The profile points to a file outside its own folder: {0}", f));
            if (!File.Exists(full)) throw new FileNotFoundException(L.T("The profile needs a file that is missing: {0}", f));
            extra.Add(f);
        }
        string name = p.FileName, target = Path.Combine(UserFolder, name);
        for (int i = 2; Directory.Exists(target) || File.Exists(Path.Combine(UserFolder, name + ".ovpn")); i++)
            target = Path.Combine(UserFolder, name = $"{p.FileName} ({i})");
        Directory.CreateDirectory(target);
        LimitAccess(target);
        foreach (string f in extra)
        {
            string to = Path.Combine(target, f);
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(Path.Combine(from, f), to);
        }
        string file = Path.Combine(target, name + ".ovpn");
        File.Copy(source, file);
        return Read(file, true);
    }

    /// <summary>Moves the profile to the Recycle Bin. A folder that the import made goes with it.</summary>
    public void Delete(Profile p)
    {
        if (!p.CanDelete) throw new InvalidOperationException(L.T("This profile belongs to all users of the PC. Only an administrator can delete it."));
        string dir = Path.GetDirectoryName(p.Path)!;
        bool own = !string.Equals(dir, UserFolder, StringComparison.OrdinalIgnoreCase)
            && string.Equals(Path.GetFileName(dir), p.FileName, StringComparison.OrdinalIgnoreCase)
            && Directory.GetFiles(dir, "*.ovpn", System.IO.SearchOption.AllDirectories).Length == 1;
        if (own) FileSystem.DeleteDirectory(dir, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
        else FileSystem.DeleteFile(p.Path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
    }

    /// <summary>Only this user, Windows and administrators can open the folder.</summary>
    public static void LimitAccess(string folder)
    {
        var rules = new DirectorySecurity();
        rules.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        foreach (var who in new[] { WindowsIdentity.GetCurrent().User!, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                                    new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null) })
            rules.AddAccessRule(new(who, FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        new DirectoryInfo(folder).SetAccessControl(rules);
    }
}
