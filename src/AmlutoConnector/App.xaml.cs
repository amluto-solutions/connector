using System.Windows;
using System.Windows.Threading;
using AmlutoConnector.Core;
using AmlutoConnector.UI;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace AmlutoConnector;

public partial class App : Application
{
    Mutex? _single; EventWaitHandle? _show, _end;
    AppModel _model = null!; MainWindow _main = null!; TrayWindow _small = null!;
    Forms.NotifyIcon _tray = null!; readonly Dictionary<string, System.Drawing.Icon> _icons = []; string _look = "";
    System.Windows.Controls.ContextMenu? _menu;
    bool _wasConnected, _live, _quit; VpnState _last;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Windows started this copy with an administrator, only to allow a user. It opens no window and no data.
        if (e.Args is [UserApproval.Argument, var sid]) { Shutdown(UserApproval.Allow(sid)); return; }
        string id = "AmlutoConnector-" + StableHash(AppData.Folder);   // one app for each data folder
        _single = new Mutex(true, @"Local\" + id, out bool first);
        _show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\" + id + "-show");
        _end = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\" + id + "-end");
        if (e.Args.Contains("--quit"))   // the installer: the running app disconnects and closes. Code 1: it is still open
        {
            bool closed = true;
            if (!first) { _end.Set(); try { closed = _single.WaitOne(TimeSpan.FromSeconds(15)); if (closed) _single.ReleaseMutex(); } catch (AbandonedMutexException) { } }
            Shutdown(closed ? 0 : 1); return;
        }
        if (!first) { _show.Set(); Shutdown(); return; }   // the app already runs: open its window
        VpnConnection.EndLeftover();
        _model = new AppModel(); Theme.Start(_model.Settings.Theme); L.Use(_model.Settings.Language);
        _main = new MainWindow(_model); _small = new TrayWindow(_model, p => { if (p is not null) _main.Open(p); OpenMain(); });
        ShowOnTaskbar("disconnected"); if (!e.Args.Contains("--hidden") && !Host.StartedByWindows) OpenMain();
        Dispatcher.BeginInvoke(DispatcherPriority.Background, Later);
    }

    void AutoConnect()
    {
        _model.Ready -= AutoConnect;
        if (_model.Active is null && _model.Profiles.FirstOrDefault(p => p.AutoConnect) is { } auto) { _model.Toggle(auto, _main); if (auto.ShowSignIn && !_main.IsVisible) OpenOne(); }
    }

    /// <summary>Everything that the first picture on the screen does not need.</summary>
    void Later()
    {
        MakeTray();
        // Prepare both windows now, so that they open at once later.
        Warm.Up(_model, _main, _small);
        ThreadPool.RegisterWaitForSingleObject(_end!, (_, _) => Dispatcher.BeginInvoke(async () => await QuitAsync()), null, -1, true);
        ThreadPool.RegisterWaitForSingleObject(_show!, (_, _) => Dispatcher.BeginInvoke(OpenMain), null, -1, false);
        SystemEvents.PowerModeChanged += (_, e) => { if (e.Mode == PowerModes.Resume) Dispatcher.BeginInvoke(() => _model.Active?.Reconnect()); };
        SessionEnding += (_, _) => _model.Active?.Disconnect();
        _model.VpnChanged += OnVpn;
        AppData.DeleteOldLogs();
        // After a start of Windows, the OpenVPN service can come later than this app.
        if (_model.HasProblem) _model.Ready += AutoConnect; else AutoConnect();
        var daily = new DispatcherTimer { Interval = TimeSpan.FromHours(6) }; daily.Tick += async (_, _) => await _model.CheckForUpdateAsync(); daily.Start();
        _ = _model.CheckForUpdateAsync();
    }

    void OpenMain() { _small.Away(); if (_main.WindowState == WindowState.Minimized) _main.WindowState = WindowState.Normal; _main.Show(); _main.Activate(); }
    /// <summary>Only one window at a time: the app when it is open (also minimized), or else the small window.</summary>
    void OpenOne() { if (_main.IsVisible) OpenMain(); else _small.Open(); }
    bool MainOnScreen => _main.IsVisible && _main.WindowState != WindowState.Minimized;

    void MakeTray()
    {
        foreach (string n in new[] { "connected", "connecting", "disconnected", "error" })
        {
            using var s = GetResourceStream(new Uri($"pack://application:,,,/icons/tray-{n}.ico")).Stream;
            _icons[n] = new System.Drawing.Icon(s, Forms.SystemInformation.SmallIconSize);
        }
        _tray = new Forms.NotifyIcon { Icon = _icons["disconnected"], Text = L.T("Amluto Connector: not connected"), Visible = true };
        _tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Right) ShowMenu(); if (e.Button != Forms.MouseButtons.Left) return; if (_main.IsVisible) OpenMain(); else if (_small.IsVisible && !_small.IsMessage) _small.Away(); else if (DateTime.UtcNow - _small.HiddenAt > TimeSpan.FromMilliseconds(300)) _small.Open(); };
        _tray.BalloonTipClicked += (_, _) => OpenOne();
        _main.StateChanged += (_, _) => { if (MainOnScreen) _small.Away(); };   // opened again from the taskbar
    }

    void ShowMenu()
    {
        if (_menu is not null) _menu.IsOpen = false;
        _menu = TrayMenu.Make(_model, p => { _model.Toggle(p, null); if (p.ShowSignIn) OpenOne(); }, OpenMain, () => { _main.ShowSettings(); OpenMain(); }, () => { _main.ShowAbout(); OpenMain(); }, async () => await QuitAsync());
        TrayMenu.Show(_menu);
    }

    void ShowOnTaskbar(string look)
    {
        _look = look; _main.Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri($"pack://application:,,,/icons/{(look == "disconnected" ? "app" : "app-" + look)}.ico"));
    }

    void OnVpn(ProfileVm p)
    {
        string look = p.Look switch { Look.On => "connected", Look.Bad => "error", Look.Off => "disconnected", _ => "connecting" };
        _tray.Icon = _icons[look];
        if (_look != look) ShowOnTaskbar(look);
        string text = $"{p.Name}: {p.Short}"; _tray.Text = text.Length > 60 ? text[..60] : text;
        bool lost = _wasConnected && p.State is VpnState.Reconnecting or VpnState.Failed && _wasConnected;
        // L.T("Off") is news only after a connection, not when the user cancels a sign-in.
        bool news = p.State != _last && (p.State is VpnState.Connected or VpnState.Failed || lost || p.State == VpnState.Off && _live);
        // The status line has a clock, so a screen reader gets the state on its own.
        if (p.State != _last && (MainOnScreen ? _main : _small.IsVisible ? _small : (Window?)null) is { } shown) Live.Tell(shown, text);
        _last = p.State; if (p.State == VpnState.Connected) _live = true; else if (p.State is VpnState.Off or VpnState.Failed) _live = false;
        int seconds = _model.Settings.MessageSeconds;
        if (news && seconds > 0 && !_quit && !MainOnScreen) _small.Message(seconds);
        // A lost connection is important, so Windows tells it when the app's own message is off.
        else if (lost && seconds == 0) _tray.ShowBalloonTip(5000, L.T("VPN connection lost"), p.State == VpnState.Failed ? L.T("{0} is not connected.", p.Name) : L.T("{0} connects again now.", p.Name), Forms.ToolTipIcon.Warning);
        if (p.State == VpnState.NeedsSignIn && !MainOnScreen && !_small.IsVisible) _tray.ShowBalloonTip(5000, p.Name, L.T("The VPN needs you to sign in. Click here."), Forms.ToolTipIcon.Info);
        // The app is open but can be behind another window: its taskbar button asks for the user, until the user looks or the VPN connects.
        if (MainOnScreen && !_main.IsActive && (lost || p.State is VpnState.Failed or VpnState.NeedsSignIn)) Theme.Flash(_main, true); else if (p.State is VpnState.Connected or VpnState.Off) Theme.Flash(_main, false);
        if (p.State is VpnState.Connected) _wasConnected = true; else if (p.State is VpnState.Reconnecting or VpnState.Failed or VpnState.Off or VpnState.Disconnecting) _wasConnected = false;
    }

    async Task QuitAsync()
    {
        _quit = true; if (_model.Active is { } a) { a.Disconnect(); for (int i = 0; i < 100 && a.IsActive; i++) await Task.Delay(50); }
        _tray.Visible = false; _tray.Dispose(); Shutdown();
    }

    static int StableHash(string s) { unchecked { int h = 17; foreach (char c in s.ToLowerInvariant()) h = h * 31 + c; return h & 0x7fffffff; } }
}
