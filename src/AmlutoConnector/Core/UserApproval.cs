using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;

namespace AmlutoConnector.Core;

public enum ApprovalResult { Allowed, Refused, Failed }

/// <summary>
/// OpenVPN's service starts a profile from the user's own folder only for administrators and for one local group.
/// This adds the user to that group. This app starts a second time for it, with an administrator, does only this, and ends.
/// OpenVPN itself still runs with the normal rights of the user.
/// </summary>
public static class UserApproval
{
    public const string Argument = "--allow-user";
    /// <summary>OpenVPN reads the name from the same place. Only an administrator can change it.</summary>
    public static string Group { get { using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\OpenVPN"); return key?.GetValue("ovpn_admin_group") is string { Length: > 0 } g ? g : "OpenVPN Administrators"; } }

    /// <summary>The service answers in English on each PC: "... requires admin approval ... adding your account to the "group" group".</summary>
    public static bool IsNeeded(long code, string answer) => code == 0x20000001 && answer.Contains("admin approval", StringComparison.Ordinal);

    /// <summary>The tests put another answer here, because Windows asks for an administrator.</summary>
    public static Func<Task<ApprovalResult>> Ask { get; set; } = AskWindowsAsync;

    static async Task<ApprovalResult> AskWindowsAsync()
    {
        using var me = WindowsIdentity.GetCurrent();
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"{Argument} {me.User!.Value}") { UseShellExecute = true, Verb = "runas" });
            if (p is null) return ApprovalResult.Failed;
            await p.WaitForExitAsync(); return p.ExitCode == 0 ? ApprovalResult.Allowed : ApprovalResult.Failed;
        }
        catch (Win32Exception e) { return e.NativeErrorCode == 1223 ? ApprovalResult.Refused : ApprovalResult.Failed; }   // 1223: the person said no
    }

    /// <summary>The second start, with an administrator. Gives 0, or the error number of Windows.</summary>
    public static int Allow(string sid) => Allow(sid, Group);
    public static int Allow(string sid, string group)
    {
        byte[] id;
        try { var s = new SecurityIdentifier(sid); id = new byte[s.BinaryLength]; s.GetBinaryForm(id, 0); } catch (ArgumentException) { return 87; }
        // Only a person. A group such as "Everyone" would open this to all users of the PC.
        var name = new char[256]; var domain = new char[256]; int n = name.Length, d = domain.Length;
        if (!LookupAccountSid(null, id, name, ref n, domain, ref d, out int kind)) return Marshal.GetLastWin32Error();
        if (kind != 1) return 87;
        var info = new GroupInfo { Name = group, Comment = "Members can start any OpenVPN profile." };
        int r = NetLocalGroupAdd(null, 1, ref info, IntPtr.Zero);
        if (r is not (0 or 1379 or 2223)) return r;   // 1379 and 2223: the group exists
        var pin = GCHandle.Alloc(id, GCHandleType.Pinned);
        try { IntPtr member = pin.AddrOfPinnedObject(); r = NetLocalGroupAddMembers(null, group, 0, ref member, 1); } finally { pin.Free(); }
        return r == 1378 ? 0 : r;   // 1378: the user is in the group
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct GroupInfo { public string Name; public string Comment; }
    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetLocalGroupAdd(string? server, int level, ref GroupInfo info, IntPtr error);
    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetLocalGroupAddMembers(string? server, string group, int level, ref IntPtr member, int count);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool LookupAccountSid(string? system, byte[] sid, [Out] char[] name, ref int nameLength, [Out] char[] domain, ref int domainLength, out int kind);
}
