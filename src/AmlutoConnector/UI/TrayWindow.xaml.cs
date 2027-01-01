using AmlutoConnector.Core;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace AmlutoConnector.UI;

/// <summary>The small window above the clock. It also shows a change of the connection for some seconds.</summary>
public partial class TrayWindow : Window
{
    readonly AppModel _app; readonly Action<ProfileVm?> _openMain;
    readonly DispatcherTimer _message = new(); bool _openedByMessage;
    public DateTime HiddenAt { get; private set; }
    /// <summary>True while the window shows a change and goes away by itself.</summary>
    public bool IsMessage => _message.IsEnabled;

    public TrayWindow(AppModel app, Action<ProfileVm?> openMain)
    {
        _app = app; _openMain = openMain; InitializeComponent(); DataContext = app;
        SizeChanged += (_, _) => Place(); Deactivated += (_, _) => { if (OwnedWindows.Count == 0 && !_app.KeepOnTop && !IsMessage) Away(); };
        Activated += (_, _) => _message.Stop();   // the user works in it now
        _message.Tick += (_, _) => EndMessage();
        // The connection is ready while the user works in another window: this window has done its work.
        bool kept = _app.KeepOnTop; _app.PropertyChanged += (_, _) => { bool now = _app.KeepOnTop; if (kept && !now && IsVisible && !IsActive && !IsMessage) Away(); kept = now; if (_app.Main?.ShowTraffic != true) ShowInfo(false); };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Away(); };
        Closing += (_, e) => { e.Cancel = true; Away(); };
    }

    /// <summary>Shows the state without taking the focus from the user's work.</summary>
    public void Message(int seconds)
    {
        if (!IsVisible) { _openedByMessage = true; ShowActivated = false; Show(); Place(); ShowActivated = true; }
        else if (!IsMessage) _openedByMessage = false;
        _message.Interval = TimeSpan.FromSeconds(seconds); _message.Stop(); _message.Start();
    }
    void EndMessage()
    {
        // A question for a code stays until the user answers or closes it. Without it, the VPN waits and nobody knows.
        if (IsMouseOver || Info.IsVisible || _app.Main?.State == VpnState.NeedsSignIn) { _message.Interval = TimeSpan.FromSeconds(1); return; }
        _message.Stop(); if (_openedByMessage || !_app.KeepOnTop) Away();
    }

    void CloseClick(object s, RoutedEventArgs e) => Away();
    public void Away() { _message.Stop(); ShowInfo(false); HiddenAt = DateTime.UtcNow; Hide(); }
    // At the start, Warm prepares this window outside the screen. It must stay there.
    void Place() { if (Left < -20000) return; var a = Theme.Screen(); MaxHeight = Math.Max(200, a.Height - 24); Left = a.Right - ActualWidth - 12; Top = a.Bottom - ActualHeight - 12; }
    public void Open() { _message.Stop(); Show(); Place(); Activate(); }
    void ToggleClick(object s, RoutedEventArgs e) { if (_app.Main is { } p) _app.Toggle(p, this); }
    void RepairClick(object s, RoutedEventArgs e) => _app.Repair();
    void InfoClick(object s, RoutedEventArgs e) { bool show = !Info.IsVisible; if (show) _app.Main?.LoadInfo(); ShowInfo(show); }
    void ShowInfo(bool show) { Info.Visibility = show ? Visibility.Visible : Visibility.Collapsed; InfoText.Text = show ? L.T("Hide info") : L.T("Info"); }
    void OpenClick(object s, RoutedEventArgs e) { var p = _app.Main; Away(); _openMain(p); }
}
