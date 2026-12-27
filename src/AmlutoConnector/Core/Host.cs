using System.IO;
using Microsoft.Win32;

namespace AmlutoConnector.Core;

/// <summary>What is different between the normal app and the copy from the Microsoft Store (built with -p:Store=true).</summary>
public static class Host
{
#if STORE
    public static bool IsStore => true;
    const string Task = "AmlutoConnectorStart";

    /// <summary>Windows hides the normal AppData files of a Store app from openvpn.exe. It can read this folder.</summary>
    public static string DataFolder => Windows.Storage.ApplicationData.Current.LocalFolder.Path;

    public static bool StartedByWindows
    {
        get
        {
            try { return Windows.ApplicationModel.AppInstance.GetActivatedEventArgs()?.Kind == Windows.ApplicationModel.Activation.ActivationKind.StartupTask; }
            catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException) { return false; }
        }
    }

    public static async void StartWithWindows(bool on)
    {
        try
        {
            var task = await Windows.ApplicationModel.StartupTask.GetAsync(Task);
            if (!on) task.Disable();
            // After the user turned it off in Windows, only Windows Settings can turn it on again.
            else if (await task.RequestEnableAsync() is Windows.ApplicationModel.StartupTaskState.DisabledByUser)
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:startupapps") { UseShellExecute = true })?.Dispose();
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or System.Runtime.InteropServices.COMException or System.ComponentModel.Win32Exception) { }
    }
#else
    public static bool IsStore => false;
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static string DataFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AmlutoConnector");
    public static bool StartedByWindows => false;   // the entry has --hidden

    public static void StartWithWindows(bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) key.SetValue("AmlutoConnector", $"\"{Environment.ProcessPath}\" --hidden"); else key.DeleteValue("AmlutoConnector", false);
    }
#endif
}
