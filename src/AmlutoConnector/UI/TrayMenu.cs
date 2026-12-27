using AmlutoConnector.Core;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;

namespace AmlutoConnector.UI;

/// <summary>The right-click menu of the tray icon, in the colours of the app.</summary>
public static class TrayMenu
{
    public static ContextMenu Make(AppModel app, Action<ProfileVm> toggle, Action open, Action settings, Action about, Action quit)
    {
        var m = new ContextMenu();
        var logo = new Image { Width = 20, Height = 20, Source = new BitmapImage(new Uri("pack://application:,,,/AmlutoConnector;component/icons/app-256.png")) };
        var title = Item("Amluto Connector", logo, null); title.IsEnabled = false; title.FontWeight = FontWeights.SemiBold; m.Items.Add(title); m.Items.Add(new Separator());
        foreach (var p in app.Profiles) m.Items.Add(Item(L.T(p.IsActive ? L.T("Disconnect {0}") : L.T("Connect {0}"), p.Name), new ConnectorMark { DataContext = p, Width = 20, Height = 18 }, () => toggle(p)));
        if (app.Profiles.Count > 0) m.Items.Add(new Separator());
        m.Items.Add(Item(L.T("Open"), Glyph("\uE8A7"), open)); m.Items.Add(Item(L.T("Settings"), Glyph("\uE713"), settings)); m.Items.Add(Item(L.T("About"), Glyph("\uE946"), about));
        m.Items.Add(new Separator()); m.Items.Add(Item(L.T("Quit"), Glyph("\uE7E8"), quit));
        return m;
    }

    static Window? _host;
    /// <summary>
    /// Opens at the pointer. Windows closes a menu on a click in another program only if this program is active, and a tray
    /// icon has no window. So an invisible window of one pixel becomes active first, and goes away with the menu.
    /// </summary>
    public static void Show(ContextMenu m)
    {
        var host = _host ??= new Window { Width = 1, Height = 1, Left = 0, Top = 0, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true, Opacity = 0, ShowInTaskbar = false, Title = "Menu" };
        void Gone(object? s, EventArgs e) => m.IsOpen = false;
        host.Show(); host.Activate(); host.Deactivated += Gone;
        m.Closed += (_, _) => { host.Deactivated -= Gone; host.Hide(); };
        m.PlacementTarget = host; m.Placement = PlacementMode.MousePoint; m.IsOpen = true; m.Focus();
    }

    static MenuItem Item(string text, FrameworkElement icon, Action? run)
    {
        // A TextBlock, because a plain text would lose the first "_" of a profile name.
        var i = new MenuItem { Header = new TextBlock { Text = text, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 300 }, Icon = icon };
        AutomationProperties.SetName(i, text); if (run is not null) i.Click += (_, _) => run(); return i;
    }
    static TextBlock Glyph(string s) { var t = new TextBlock { Text = s, FontSize = 15 }; t.SetResourceReference(FrameworkElement.StyleProperty, "Glyph"); return t; }
}
