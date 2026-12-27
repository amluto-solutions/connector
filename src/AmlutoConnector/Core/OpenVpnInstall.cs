using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace AmlutoConnector.Core;

public enum InstallState { Ready, Missing, TooOld, Stopped }

/// <summary>Checks the installed OpenVPN community package.</summary>
public sealed record OpenVpnInstall(InstallState State, Version? Version, string ConfigFolder, bool HasConnect = false)
{
    /// <summary>The lowest supported version. This is the only place that names it.</summary>
    public static readonly Version Lowest = new(2, 7);
    public const string DownloadPage = "https://openvpn.net/community-downloads/";
    public const string Service = "OpenVPNServiceInteractive";

    public string? Title => State switch
    {
        InstallState.Missing => L.T("OpenVPN is not installed"),
        InstallState.TooOld => L.T("OpenVPN is too old"),
        InstallState.Stopped => L.T("The OpenVPN service is stopped"),
        _ => null,
    };
    static string How => L.T("Select \u201cGet OpenVPN\u201d, download the Windows 64-bit installer and run it. This message goes away when OpenVPN is ready.");
    public string? Problem => State switch
    {
        InstallState.Missing => L.T("This app needs the free OpenVPN community program to connect.") + " " + (HasConnect ? L.T("You have OpenVPN Connect, but that is a different program.") + " " : "") + How,
        InstallState.TooOld => L.T("You have version {0}. This app needs version {1} or later.", Version, Lowest) + " " + How,
        InstallState.Stopped => L.T("OpenVPN is installed, but its Windows service does not run. Start it here (Windows asks for an administrator), or restart the PC."),
        _ => null,
    };
    public string Remedy => State == InstallState.Stopped ? L.T("Start the service") : L.T("Get OpenVPN");

    public static OpenVpnInstall Check()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\OpenVPN");
        string? exe = key?.GetValue("exe_path") as string;
        string config = key?.GetValue("config_dir") as string ?? @"C:\Program Files\OpenVPN\config";
        if (exe is null || !File.Exists(exe))
            return new(InstallState.Missing, null, config, Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "OpenVPN Connect")));
        var info = FileVersionInfo.GetVersionInfo(exe);
        var version = new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart);
        if (version < Lowest) return new(InstallState.TooOld, version, config);
        bool runs = Directory.EnumerateFiles(@"\\.\pipe\").Any(p => p.EndsWith(@"openvpn\service", StringComparison.OrdinalIgnoreCase));
        return new(runs ? InstallState.Ready : InstallState.Stopped, version, config);
    }

    /// <summary>Windows asks for an administrator. False if the user says no.</summary>
    public static bool StartService()
    {
        try { Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sc.exe"), "start " + Service) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden })?.Dispose(); return true; }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }
}
