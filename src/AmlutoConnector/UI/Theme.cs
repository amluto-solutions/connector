using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace AmlutoConnector.UI;

/// <summary>Light and dark colours. "system" follows Windows, also while the app runs.</summary>
public static class Theme
{
    public static bool Dark { get; private set; }
    static string _choice = "system";

    public static void Start(string choice)
    {
        SystemEvents.UserPreferenceChanged += (_, e) =>
        { if (e.Category == UserPreferenceCategory.General && _choice == "system") Application.Current?.Dispatcher.BeginInvoke(() => Apply("system")); };
        Apply(choice);
    }

    public static string[] Colours(bool dark) => dark
        ? ["#14202E", "#1D2C3D", "#EDF3F9", "#A9B8C9", "#33465A", "#48CDEB", "#0E2542", "#6FDC9C", "#FF929A", "#66788C", "#F5B841"]
        : ["#FFFFFF", "#F3F6FA", "#13243A", "#56657A", "#CDD8E4", "#1E6EBC", "#FFFFFF", "#14733F", "#B3262F", "#8494A7", "#D99A16"];

    public static void Apply(string choice)
    {
        _choice = choice;
        Dark = choice == "dark" || choice != "light" &&
            Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;
        string[] c = Colours(Dark);
        string[] n = ["Back", "Panel", "Text", "Soft", "Line", "Accent", "OnAccent", "Good", "Bad", "Off", "Wait"];
        for (int i = 0; i < n.Length; i++)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c[i])); b.Freeze();
            Application.Current.Resources[n[i]] = b;
        }
        foreach (Window w in Application.Current.Windows) Frame(w);
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int what, ref int value, int size);

    [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr window, IntPtr area, IntPtr region, uint how);
    public static void Redraw(Window w) => RedrawWindow(new WindowInteropHelper(w).Handle, IntPtr.Zero, IntPtr.Zero, 0x85);   // invalidate, erase, with all children

    /// <summary>Gives the Windows title bar the same light or dark look.</summary>
    public static void Frame(Window w)
    {
        IntPtr h = new WindowInteropHelper(w).Handle; int on = Dark ? 1 : 0;
        if (h != IntPtr.Zero) DwmSetWindowAttribute(h, 20, ref on, 4);
    }
}
