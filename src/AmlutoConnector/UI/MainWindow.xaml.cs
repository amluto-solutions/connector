using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AmlutoConnector.Core;

namespace AmlutoConnector.UI;

public partial class MainWindow : Window
{
    readonly AppModel _app;
    public MainWindow(AppModel app)
    {
        _app = app; InitializeComponent(); DataContext = app;
        Height = Math.Min(Height, Theme.Screen().Height - 16);   // at a scale of 200 %, a small screen has less room than the window wants
        Words(); L.Changed += Words;
        SourceInitialized += (_, _) => Theme.Frame(this);
        Closing += (_, e) => { e.Cancel = true; Hide(); };   // X hides the window; the VPN stays on
        _app.PropertyChanged += (_, _) => { StayOnTop(); if (HistoryBox.IsExpanded && _historyCount != _app.History.Entries.Count) ShowHistory(); };
        // A maximized window on top would hide every other program.
        void StayOnTop() { bool on = _app.KeepOnTop && WindowState != WindowState.Maximized; if (Topmost != on) Topmost = on; if (on && IsVisible) Theme.EnsureOnTop(this); }
        StayOnTop(); Deactivated += (_, _) => Dispatcher.BeginInvoke(StayOnTop); IsVisibleChanged += (_, _) => Dispatcher.BeginInvoke(StayOnTop);
        // On some PCs, a fast change of size (a drag to the top of the screen) leaves black areas and old pictures.
        // So the whole window is drawn again when the size is stable, and once more after the Windows animation.
        var draw = new DispatcherTimer(DispatcherPriority.Background); int left = 0;
        draw.Tick += (_, _) => { Theme.Redraw(this); if (--left <= 0) draw.Stop(); };
        void DrawSoon() { left = 3; draw.Stop(); draw.Interval = TimeSpan.FromMilliseconds(150); draw.Start(); }
        SizeChanged += (_, _) => DrawSoon(); StateChanged += (_, _) => { Dispatcher.BeginInvoke(StayOnTop); DrawSoon(); }; DpiChanged += (_, _) => DrawSoon();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && ListView.Visibility != Visibility.Visible) { View(ListView); e.Handled = true; } };
    }

    static string Version => typeof(MainWindow).Assembly.GetName().Version!.ToString(3);
    static ProfileVm Of(object s) => (ProfileVm)((FrameworkElement)s).DataContext;
    ProfileVm Shown => (ProfileVm)DetailView.DataContext;
    void View(UIElement v) { foreach (UIElement x in new UIElement[] { ListView, DetailView, SettingsView, AboutView }) x.Visibility = x == v ? Visibility.Visible : Visibility.Collapsed; }
    public void Open(ProfileVm p) { if (DetailView.DataContext is ProfileVm old) old.PropertyChanged -= ShownChanged; DetailView.DataContext = p; p.PropertyChanged += ShownChanged; OptPass.Clear(); ShowDots(null, null); OptNote.Visibility = ServerNote.Visibility = Visibility.Collapsed; InfoBox.IsExpanded = LogBox.IsExpanded = HistoryBox.IsExpanded = false; View(DetailView); Back.Focus(); }
    static void Web(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

    void ToggleClick(object s, RoutedEventArgs e) => _app.Toggle(Of(s), this);
    void BigClick(object s, RoutedEventArgs e) => _app.Toggle(Shown, this);
    void OpenClick(object s, RoutedEventArgs e) => Open(Of(s));
    void BackClick(object s, RoutedEventArgs e) => View(ListView);
    void UpClick(object s, RoutedEventArgs e) => _app.Move(Shown, -1);
    void DownClick(object s, RoutedEventArgs e) => _app.Move(Shown, 1);
    void ForgetClick(object s, RoutedEventArgs e) => Shown.Forget();
    void ShowDots(object? s, RoutedEventArgs? e) => Dots.Visibility = DetailView.DataContext is ProfileVm { HasSaved: true } && OptPass.Password.Length == 0 && !OptPass.IsKeyboardFocused ? Visibility.Visible : Visibility.Collapsed;
    void ShownChanged(object? s, System.ComponentModel.PropertyChangedEventArgs e) { if (e.PropertyName is null) ShowDots(null, null); }
    void SaveSignInClick(object s, RoutedEventArgs e)
    {
        string user = OptUser.Text.Trim(); OptNote.Visibility = user.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (user.Length == 0) { OptUser.Focus(); return; }
        Shown.SetSignIn(user, OptPass.Password); OptPass.Clear(); Say((Button)s, L.T("Saved"));
    }
    void SaveServerClick(object s, RoutedEventArgs e) => ServerSaved(Shown.SetServer(OptServer.Text, OptPort.Text), (Button)s);
    void ResetServerClick(object s, RoutedEventArgs e) => ServerSaved(Shown.SetServer("", ""), null);
    void ServerSaved(string? wrong, Button? b) { ServerNote.Text = wrong ?? ""; ServerNote.Visibility = wrong is null ? Visibility.Collapsed : Visibility.Visible; if (wrong is not null) return; OptServer.SetCurrentValue(TextBox.TextProperty, Shown.ServerText); OptPort.SetCurrentValue(TextBox.TextProperty, Shown.PortText); if (b is not null) Say(b, L.T("Saved")); }
    void ForgetUserClick(object s, RoutedEventArgs e) => Shown.ForgetUser();
    void ClearClick(object s, RoutedEventArgs e) { _app.History.Clear(); Shown.All(); ShowHistory(); }
    void GetClick(object s, RoutedEventArgs e) => _app.Repair();
    void UpdateClick(object s, RoutedEventArgs e) => Web(Links.Releases + "/latest");
    void SetupClick(object s, RoutedEventArgs e) { _app.Settings.SetupDone = true; _app.SetStartWithWindows(SetupStart.IsChecked == true); _app.All(); }

    void SettingsClick(object s, RoutedEventArgs e) => ShowSettings();
    public void ShowSettings()
    {
        AutoStart.IsChecked = _app.Settings.StartWithWindows && _app.Settings.SetupDone; Updates.IsChecked = _app.Settings.CheckForUpdates; OnTop.IsChecked = _app.Settings.OnTop; SetSeconds(_app.Settings.MessageSeconds);
        (_app.Settings.Theme switch { "light" => TLight, "dark" => TDark, _ => TSystem }).IsChecked = true; if (Host.IsStore) Updates.Visibility = Visibility.Collapsed; View(SettingsView);
    }
    /// <summary>The texts that this file sets, again in the new language.</summary>
    void Words()
    {
        AppVersion.Text = L.T("Version {0}", Version); if (SettingsView.IsVisible) SetSeconds(_app.Settings.MessageSeconds);
        LanguageBox.Hint = _app.Settings.Language == "system" ? L.T("Same as Windows") : L.All.First(l => l.Code == L.Code).Name;
        SortHistory.Content = Order(_app.Settings.HistoryOldestFirst); SortLog.Content = Order(!_app.Settings.LogNewestFirst); if (HistoryBox.IsExpanded) ShowHistory();
        foreach (RadioButton b in Languages.Children) if ((string)b.Tag == "system") b.Content = L.T("Same as Windows");
        UpdateText.Visibility = Visibility.Collapsed; _app.All(); foreach (var p in _app.Profiles) p.All();
    }
    void LanguagesOpened(object s, RoutedEventArgs e)
    {
        if (Languages.Children.Count == 0)
            foreach (var (code, name) in L.All.Prepend(("system", L.T("Same as Windows"))))
            {
                var b = new RadioButton { Content = name, Tag = code, GroupName = L.T("Language"), Style = (Style)FindResource("Choice"), IsChecked = _app.Settings.Language == code };
                b.Checked += (_, _) => { _app.Settings.Language = code; _app.Settings.Save(); L.Use(code); Words(); }; Languages.Children.Add(b);
            }
    }
    void AboutClick(object s, RoutedEventArgs e) => ShowAbout();
    public void ShowAbout()
    {
        VpnVersion.Text = _app.Install.Version is { } v ? L.T("Uses OpenVPN {0}", v) : L.T("OpenVPN is not installed"); UpdateText.Visibility = Visibility.Collapsed;
        Logo.Source = new System.Windows.Media.Imaging.BitmapImage(new Uri($"pack://application:,,,/AmlutoConnector;component/brand/amluto-{(Theme.Dark ? "white" : "colour")}.png"));
        if (Host.IsStore) CheckNow.Visibility = Visibility.Collapsed;   // the Store updates this copy
        View(AboutView);
    }
    async void CheckNowClick(object s, RoutedEventArgs e)
    {
        CheckNow.IsEnabled = false; UpdateText.Text = L.T("Asking GitHub\u2026"); UpdateText.Visibility = Visibility.Visible;
        UpdateText.Text = await _app.AskGitHubAsync() switch
        {
            AppModel.UpdateAnswer.New => L.T("Version {0} is ready.", _app.NewVersion),
            AppModel.UpdateAnswer.Newest => L.T("You have the newest version."),
            AppModel.UpdateAnswer.NoRelease => L.T("There is no public release yet."),
            _ => L.T("GitHub did not answer. Check your internet connection and try again."),
        };
        CheckNow.IsEnabled = true;
    }
    void LinkClick(object s, RoutedEventArgs e) => Web((string)((Button)s).Tag switch { "source" => Links.Source, "releases" => Links.Releases, "report" => Links.Report(Version, _app.Install.Version?.ToString() ?? "not installed"), _ => Links.Amluto });

    /// <summary>A profile can hold a private key. The user must know that before the file leaves the app.</summary>
    bool MayExport(IEnumerable<ProfileVm> list, string what)
    {
        var missing = list.SelectMany(p => Backup.KeyFiles(p.Profile).Outside.Select(f => $"{p.Name}: {f}")).ToList();
        string more = missing.Count == 0 ? "" : "\n\n" + L.T("These key files are missing or in another folder, so they are not in the export:") + "\n" + string.Join("\n", missing);
        var open = list.Where(p => p.Profile.Text.HasPasswordFile).Select(p => p.Name).ToList(); if (open.Count > 0) more += "\n\n" + L.T("Caution: these profiles use a file with a password that anyone can read, and that file goes into a zip:") + "\n" + string.Join("\n", open);
        return Ask.Show(this, L.T("Keep this file safe"), what + more, L.T("Choose where to save it"), L.T("Cancel"));
    }
    string? Target(string name, string filter)
    {
        var d = new Microsoft.Win32.SaveFileDialog { FileName = name, DefaultExt = Path.GetExtension(name), Filter = filter };
        return d.ShowDialog(this) == true ? d.FileName : null;
    }
    void SaveTo(Button b, Action save) { try { save(); Say(b, L.T("Saved")); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { Ask.Show(this, L.T("Not exported"), x.Message, "OK", null); } }
    void ExportClick(object s, RoutedEventArgs e)
    {
        var p = Shown; p.Reload(); bool zip = Backup.KeyFiles(p.Profile).Inside.Count > 0;
        if (!MayExport([p], L.T("The profile can hold private keys. Anyone who has the file can try to use your VPN. Saved passwords are not in it."))) return;
        if (Target(p.Profile.FileName + (zip ? ".zip" : ".ovpn"), zip ? L.T("Profile with key files") + " (*.zip)|*.zip" : L.T("OpenVPN profile") + " (*.ovpn)|*.ovpn") is { } to) SaveTo((Button)s, () => Backup.ExportOne(p.Profile, to));
    }
    void ExportAllClick(object s, RoutedEventArgs e)
    {
        if (MayExport(_app.Profiles, L.T("The backup can hold private keys. Anyone who has the file can try to use your VPN. Saved passwords are not in it.")) && Target($"Amluto Connector backup {DateTime.Now:yyyy-MM-dd}.zip", L.T("Backup") + " (*.zip)|*.zip") is { } to) SaveTo((Button)s, () => Backup.ExportAll(_app.Profiles.Select(p => p.Profile).ToList(), _app.Settings, to));
    }
    void ImportAllClick(object s, RoutedEventArgs e) => AddClick(s, e);

    void AutoStartClick(object s, RoutedEventArgs e) { _app.Settings.SetupDone = true; _app.SetStartWithWindows(AutoStart.IsChecked == true); _app.All(); }
    void UpdatesClick(object s, RoutedEventArgs e) { _app.Settings.CheckForUpdates = Updates.IsChecked == true; _app.Settings.Save(); }
    void InfoOpened(object s, RoutedEventArgs e) => Shown.LoadInfo();
    void LessClick(object s, RoutedEventArgs e) => SetSeconds(_app.Settings.MessageSeconds - 1);
    void MoreClick(object s, RoutedEventArgs e) => SetSeconds(_app.Settings.MessageSeconds + 1);
    void SetSeconds(int n) { n = Math.Clamp(n, 0, 60); if (n != _app.Settings.MessageSeconds) { _app.Settings.MessageSeconds = n; _app.Settings.Save(); } Seconds.Text = n == 0 ? L.T("Off") : L.T("{0} s", n); }
    void OnTopClick(object s, RoutedEventArgs e) { _app.Settings.OnTop = OnTop.IsChecked == true; _app.Settings.Save(); _app.All(); }
    void ThemeClick(object s, RoutedEventArgs e) { string t = (string)((RadioButton)s).Tag; if (t == _app.Settings.Theme) return; _app.Settings.Theme = t; _app.Settings.Save(); Theme.Apply(t); }

    void DeleteClick(object s, RoutedEventArgs e)
    {
        var p = Shown;
        if (!Ask.Show(this, L.T("Delete {0}?", p.Name), L.T("The profile goes to the Recycle Bin, and its saved password is removed. OpenVPN GUI will not show it any more."), L.T("Delete"), L.T("Keep it"))) return;
        try { _app.Delete(p); View(ListView); } catch (Exception x) when (x is IOException or UnauthorizedAccessException or InvalidOperationException or OperationCanceledException) { Ask.Show(this, L.T("Not deleted"), x.Message, "OK", null); }
    }

    void AddClick(object s, RoutedEventArgs e)
    {
        var d = new Microsoft.Win32.OpenFileDialog { Filter = L.T("Profiles and backups") + " (*.ovpn, *.zip)|*.ovpn;*.zip", Multiselect = true };
        if (d.ShowDialog(this) == true) Add(d.FileNames);
    }
    static string[] Files(DragEventArgs e) => (e.Data.GetData(DataFormats.FileDrop) as string[] ?? []).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".ovpn" or ".zip").ToArray();
    void OnDragOver(object s, DragEventArgs e)
    {
        e.Handled = true;
        if (_dragged is { } p)
        {
            double y = e.GetPosition(ListScroll).Y; if (y < 36) ListScroll.ScrollToVerticalOffset(ListScroll.VerticalOffset - 10); else if (y > ListScroll.ActualHeight - 36) ListScroll.ScrollToVerticalOffset(ListScroll.VerticalOffset + 10);
            e.Effects = DragDropEffects.Move; ShowPlace(p, Gap(e)); return;
        }
        bool ok = Files(e).Length > 0;
        e.Effects = ok ? DragDropEffects.Copy : DragDropEffects.None; DropHint.Visibility = ok ? Visibility.Visible : Visibility.Collapsed;
    }
    void OnDragLeave(object s, DragEventArgs e)   // also comes for each part inside the window
    {
        var at = e.GetPosition(this); if (at.X > 0 && at.Y > 0 && at.X < ActualWidth && at.Y < ActualHeight) return;
        DropHint.Visibility = Visibility.Collapsed; if (_dragged is { } p) ShowPlace(p, -1);
    }
    void OnDrop(object s, DragEventArgs e)
    {
        e.Handled = true; DropHint.Visibility = Visibility.Collapsed;
        if (_dragged is { } p) { int gap = Gap(e), from = _app.Profiles.IndexOf(p); _app.MoveTo(p, gap > from ? gap - 1 : gap); return; }
        // Later, because a question here would stop the program that the file comes from.
        string[] files = Files(e); if (files.Length > 0) Dispatcher.BeginInvoke(() => { Activate(); Add(files); });
    }

    // A card moves when the user drags it. A line shows its new place.
    ProfileVm? _held, _dragged; Point _from;
    void CardDown(object s, MouseButtonEventArgs e)
    {
        _held = null; if (_app.Profiles.Count < 2) return;
        for (var x = e.OriginalSource as DependencyObject; x is not null && x != s; x = x is Visual ? VisualTreeHelper.GetParent(x) : LogicalTreeHelper.GetParent(x)) if (x is TextBox or PasswordBox or CheckBox) return;
        _held = Of(s); _from = e.GetPosition(this);
    }
    void CardMove(object s, MouseEventArgs e)
    {
        if (_held is not { } p || e.LeftButton != MouseButtonState.Pressed) return;
        var d = e.GetPosition(this) - _from; if (Math.Abs(d.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(d.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _held = null; Mouse.Capture(null); _dragged = p; p.ShowDrag(true, false, false);
        try { DragDrop.DoDragDrop(Cards, new DataObject("AmlutoConnector.Card", p.Profile.Id), DragDropEffects.Move); }
        finally { _dragged = null; foreach (var v in _app.Profiles) v.ShowDrag(false, false, false); }
    }
    /// <summary>The space between two cards that is nearest to the pointer: 0 is above the first card.</summary>
    int Gap(DragEventArgs e)
    {
        double y = e.GetPosition(Cards).Y;
        for (int i = 0; i < _app.Profiles.Count; i++) if (Cards.ItemContainerGenerator.ContainerFromIndex(i) is FrameworkElement c && y < c.TranslatePoint(new(0, c.ActualHeight / 2), Cards).Y) return i;
        return _app.Profiles.Count;
    }
    void ShowPlace(ProfileVm p, int gap)
    {
        int from = _app.Profiles.IndexOf(p), n = _app.Profiles.Count; if (gap == from || gap == from + 1) gap = -1;   // the card is there already
        for (int i = 0; i < n; i++) _app.Profiles[i].ShowDrag(i == from, i == gap, gap == n && i == n - 1);
    }

    void Add(string[] files)
    {
        foreach (string f in files) if (f.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) AddZip(f); else AddOne(f, null);
        _app.FindProfiles(); View(ListView);
    }

    /// <summary>
    /// Gives the new profile, or nothing if it was not added. For a profile that exists already it asks, because two
    /// equal profiles can have different user names. A backup does not ask: each profile here can stand for one in the zip.
    /// </summary>
    Profile? AddOne(string f, HashSet<string>? taken)
    {
        try
        {
            if (_app.Store.FindSame(f, taken) is { } same)
            {
                string name = _app.Profiles.FirstOrDefault(v => v.Profile.Id == same.Id)?.Name ?? same.FileName;
                if (taken is not null) { taken.Add(same.Id); return null; }
                if (!Ask.Show(this, L.T("You already have this profile"), L.T("This file is exactly the same as \u201c{0}\u201d. Do you want to add it again as a duplicate? This is useful for a second user name.", name), L.T("Add a duplicate"), L.T("Do not add"))) return null;
            }
            var p = ProfileStore.Read(f);
            if (p.Text.Warnings.Count > 0 && !Ask.Show(this, L.T("{0} can run programs", p.FileName), L.T("These lines can start a program or write files on your PC. Import it only if you trust the person who made it.") + "\n\n" + string.Join("\n", p.Text.Warnings), L.T("Import it"), L.T("Do not import"))) return null;
            var added = _app.Store.Import(f); taken?.Add(added.Id);
            // A deleted profile can have had the same place. Its password must not go to the server of this one.
            _app.Vault.Forget(added.Id); _app.Settings.Profiles.Remove(added.Id); if (_app.Settings.AutoConnectId == added.Id) _app.Settings.AutoConnectId = null; _app.Settings.Save();
            return added;
        }
        catch (Exception x) when (x is IOException or InvalidDataException or UnauthorizedAccessException) { Ask.Show(this, L.T("Not imported"), $"{Path.GetFileName(f)}: {x.Message}", "OK", null); return null; }
    }

    void AddLinkClick(object s, RoutedEventArgs e)
    {
        string temp = "";
        try { temp = Backup.NewFolder(); if (WebLink.Show(this, temp) is { } f) Add([f]); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { Ask.Show(this, L.T("Not imported"), x.Message, "OK", null); }
        finally { try { if (temp != "") Directory.Delete(temp, true); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { } }
    }

    void AddZip(string zip)
    {
        string temp = "";
        try
        {
            temp = Backup.NewFolder();
            var (files, info) = Backup.Unpack(zip, temp); int added = 0; HashSet<string>? taken = files.Count > 1 ? [] : null; bool first = _app.IsEmpty; var s = _app.Settings; var order = _app.Profiles.Select(p => p.Profile.Id).ToList();
            foreach (string f in files)
            {
                if (AddOne(f, taken) is not { } p) continue;
                added++; order.Add(p.Id);
                if (info?.Profiles.FirstOrDefault(x => string.Equals(x.File, Path.GetRelativePath(temp, f).Replace('\\', '/'), StringComparison.OrdinalIgnoreCase)) is not { } old) continue;
                var mine = s.For(p.Id); mine.Name = old.Name; mine.UserName = old.SaveUser ? old.UserName : null; mine.SaveUser = old.SaveUser; mine.Change = old.Change?.Safe() is { IsEmpty: false } change ? change : null;
                if (old.AutoConnect) s.AutoConnectId ??= p.Id;
            }
            if (added > 0) s.Order = order;
            // The settings of an app that is already in use stay as they are.
            if (first && added > 0 && info?.Settings is { } old2) { s.Theme = old2.Theme is "light" or "dark" ? old2.Theme : "system"; s.OnTop = old2.OnTop; s.CheckForUpdates = old2.CheckForUpdates; s.MessageSeconds = Math.Clamp(old2.MessageSeconds, 0, 60); Theme.Apply(s.Theme); }
            s.Save();
            if (files.Count > 1) Ask.Show(this, L.T("Import finished"), L.T("Added: {0} of {1} profiles.", added, files.Count) + (added < files.Count ? " " + L.T("The others were already here, or were not imported.") : ""), "OK", null);
        }
        catch (Exception x) when (x is IOException or InvalidDataException or UnauthorizedAccessException) { Ask.Show(this, L.T("Not imported"), x.Message, "OK", null); }
        finally { try { if (temp != "") Directory.Delete(temp, true); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { } }
    }

    int _historyCount = -1; string _log = "";
    static string Order(bool oldestFirst) => oldestFirst ? L.T("Oldest first") + " \u2191" : L.T("Newest first") + " \u2193";

    void HistoryOpened(object s, RoutedEventArgs e) => ShowHistory();
    void ShowHistory()
    {
        _historyCount = _app.History.Entries.Count; SortHistory.Content = Order(_app.Settings.HistoryOldestFirst);
        var lines = Shown.History.Select(h => $"{h.StartUtc.ToLocalTime():dd MMM HH:mm}  {Export.Length(h.Seconds)}  {L.T("{0} down, {1} up", ProfileVm.Size(h.BytesIn), ProfileVm.Size(h.BytesOut))}").ToList();
        HistoryText.Text = lines.Count > 0 ? string.Join("\n", lines) : L.T("No connections yet.");
    }
    void SortHistoryClick(object s, RoutedEventArgs e) { _app.Settings.HistoryOldestFirst ^= true; _app.Settings.Save(); ShowHistory(); }
    void CopyHistoryClick(object s, RoutedEventArgs e) => Copy((Button)s, Export.Table(Shown.History, '\t'));
    void SaveHistoryClick(object s, RoutedEventArgs e) => SaveFile((Button)s, Export.Table(Shown.History, ','), "history", ".csv", L.T("Table") + " (*.csv)|*.csv");

    void LogOpened(object s, RoutedEventArgs e)
    {
        try { using var f = new FileStream(VpnConnection.LogFile(Shown.Profile), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); _log = new StreamReader(f).ReadToEnd(); }
        catch (IOException) { _log = ""; }
        ShowLog();
    }
    string SortedLog => _app.Settings.LogNewestFirst ? Export.NewestFirst(_log) : _log;
    void ShowLog()
    {
        SortLog.Content = Order(!_app.Settings.LogNewestFirst); LogText.Text = _log.Length > 0 ? SortedLog : L.T("No log yet.");
        if (_app.Settings.LogNewestFirst) LogText.ScrollToHome(); else LogText.ScrollToEnd();
    }
    void SortLogClick(object s, RoutedEventArgs e) { _app.Settings.LogNewestFirst ^= true; _app.Settings.Save(); ShowLog(); }
    void CopyLogClick(object s, RoutedEventArgs e) { if (LogToShare() is { } t) Copy((Button)s, t); }
    void SaveLogClick(object s, RoutedEventArgs e) { if (LogToShare() is { } t) SaveFile((Button)s, t, "log", ".txt", L.T("Text") + " (*.txt)|*.txt"); }
    /// <summary>If the profile cannot be read, its server name cannot be hidden, so nothing is exported.</summary>
    string? LogToShare()
    {
        if (_log.Length == 0) return null; if (HideNames.IsChecked != true) return SortedLog;
        try { string t = LogCleaner.Clean(SortedLog, File.ReadAllText(Shown.Profile.Path), Shown.UserName, _app.Settings.For(Shown.Profile.Id).Change?.Host); return Shown.LastUser.Length > 0 ? LogCleaner.Clean(t, "", Shown.LastUser) : t; }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { Ask.Show(this, L.T("Not exported"), x.Message, "OK", null); return null; }
    }

    void Copy(Button b, string text)
    {
        try { Clipboard.SetText(text); Say(b, L.T("Copied")); }
        catch (System.Runtime.InteropServices.ExternalException) { Say(b, L.T("Not copied. Try again")); }
    }
    void SaveFile(Button b, string text, string what, string ending, string filter)
    {
        var d = new Microsoft.Win32.SaveFileDialog { FileName = Export.FileName(Shown.Name, what, ending), DefaultExt = ending, Filter = filter };
        if (d.ShowDialog(this) != true) return;
        try { File.WriteAllText(d.FileName, text, new System.Text.UTF8Encoding(true)); Say(b, L.T("Saved")); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { Ask.Show(this, L.T("Not saved"), x.Message, "OK", null); }
    }
    readonly Dictionary<Button, object> _labels = [];
    async void Say(Button b, string text) { _labels.TryAdd(b, b.Content); b.SetCurrentValue(ContentProperty, text); await Task.Delay(1800);
        if (_labels.Remove(b, out var old)) { if (b.GetBindingExpression(ContentProperty) is { } live) live.UpdateTarget(); else b.Content = old; }  }
}
