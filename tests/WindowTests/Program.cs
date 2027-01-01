// Tests the windows from the inside, without a VPN server. Give it an empty folder for its data and pictures.
using System.IO; using System.Reflection; using System.Windows; using System.Windows.Controls; using System.Windows.Media; using System.Windows.Media.Imaging; using System.Windows.Threading;
using AmlutoConnector.Core; using AmlutoConnector.UI;
static class P
{
    static int bad; static void Is(string what, bool ok) { if (!ok) bad++; Console.WriteLine($"{(ok ? "pass" : "FAIL")}  {what}"); }
    static void Pump(int ms) { var f = new DispatcherFrame(); var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += (_, _) => { t.Stop(); f.Continue = false; }; t.Start(); Dispatcher.PushFrame(f); }
    static IEnumerable<T> All<T>(DependencyObject o) where T : DependencyObject { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) { var c = VisualTreeHelper.GetChild(o, i); if (c is T t) yield return t; foreach (var x in All<T>(c)) yield return x; } }
    static Button? Btn(DependencyObject o, string text) => All<Button>(o).FirstOrDefault(b => b.IsVisible && b.Content as string == text);
    [System.Runtime.InteropServices.DllImport("advapi32.dll")] static extern int RegOverridePredefKey(IntPtr key, IntPtr with);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetTopWindow(IntPtr h);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint how);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
    /// <summary>The place of a window on the screen, from the front. The property Topmost alone does not show what Windows did.</summary>
    static int PlaceOf(IntPtr window) { int n = 0; for (var h = GetTopWindow(IntPtr.Zero); h != IntPtr.Zero && n < 5000; h = GetWindow(h, 2), n++) if (h == window) return n; return -1; }
    static Button? Named(DependencyObject o, string name) => All<Button>(o).FirstOrDefault(b => b.IsVisible && System.Windows.Automation.AutomationProperties.GetName(b) == name);
    /// <summary>Puts a profile in the state after the OpenVPN service refused this Windows user.</summary>
    static void Refuse(ProfileVm p)
    {
        var no = new VpnConnection(); void Put(string name, object v) => typeof(VpnConnection).GetProperty(name)!.SetValue(no, v);
        Put("State", VpnState.Failed); Put("NeedsApproval", true); Put("Error", L.T("OpenVPN does not let this Windows user start this profile. An administrator must allow it one time."));
        typeof(ProfileVm).GetField("_c", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(p, no); p.All(); Pump(120);
    }
    static void Press(Button b) { b.RaiseEvent(new(Button.ClickEvent)); Pump(80); }
    static RenderTargetBitmap Picture(FrameworkElement e) { var r = new RenderTargetBitmap((int)e.ActualWidth * 2, (int)e.ActualHeight * 2, 192, 192, PixelFormats.Pbgra32); var v = new DrawingVisual(); using (var c = v.RenderOpen()) { c.DrawRectangle((Brush)Application.Current.Resources["Back"], null, new(0, 0, e.ActualWidth, e.ActualHeight)); c.DrawRectangle(new VisualBrush(e) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, new(0, 0, e.ActualWidth, e.ActualHeight)); } r.Render(v); return r; }
    static void Save(FrameworkElement e, string file) { var p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(Picture(e))); using var f = File.Create(file); p.Save(f); }
    static int Pixels(FrameworkElement e, Color c) { var b = Picture(e); var d = new int[b.PixelWidth * b.PixelHeight]; b.CopyPixels(d, b.PixelWidth * 4, 0); int want = c.A << 24 | c.R << 16 | c.G << 8 | c.B; return d.Count(x => x == want); }
    static void Drag(RoutedEvent what, UIElement target, IDataObject data, Point at) { var e = (DragEventArgs)Activator.CreateInstance(typeof(DragEventArgs), BindingFlags.NonPublic | BindingFlags.Instance, null, [data, DragDropKeyStates.LeftMouseButton, DragDropEffects.Copy | DragDropEffects.Move, target, at], null)!; e.RoutedEvent = what; target.RaiseEvent(e); Pump(60); }

    [STAThread] static int Main(string[] a)
    {
        string work = Path.GetFullPath(a[0]), user = Path.Combine(work, "profiles"), src = Path.Combine(work, "src"), shots = Path.Combine(work, "shots");
        foreach (string d in new[] { "data", "profiles", "src" }) if (Directory.Exists(Path.Combine(work, d))) Directory.Delete(Path.Combine(work, d), true);
        foreach (string d in new[] { user, src, shots, Path.Combine(work, "data") }) Directory.CreateDirectory(d);
        Environment.SetEnvironmentVariable("AMLUTO_CONNECTOR_DATA", Path.Combine(work, "data")); Environment.SetEnvironmentVariable("AMLUTO_CONNECTOR_PROFILES", user);
        const string text = "client\nremote test.invalid 1\nauth-user-pass\npeer-fingerprint 00:00:00:00:00:00:00:00:00:00:00:00:00:00:00:00:00:00:00:00:00:00:00:00:00:00:00:00:00:00:00:00\nstatic-challenge \"6-digit code\" 1 concat\n";   // complete, so OpenVPN keeps looking for the server
        File.WriteAllText(Path.Combine(user, "Alpha.ovpn"), text); File.WriteAllText(Path.Combine(src, "Copy.ovpn"), text); File.WriteAllText(Path.Combine(src, "Beta.ovpn"), text + "#b\n"); File.WriteAllText(Path.Combine(src, "Gamma.ovpn"), text + "setenv ALLOW_PASSWORD_SAVE 0\n");
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add((ResourceDictionary)Application.LoadComponent(new Uri("/AmlutoConnector;component/UI/Styles.xaml", UriKind.Relative)));
        Theme.Start("dark"); var model = new AppModel(); model.Settings.SetupDone = true;
        // Profiles in OpenVPN's shared folder are not part of this test.
        var main = new MainWindow(model) { ShowActivated = false }; var small = new TrayWindow(model, _ => { }) { ShowActivated = false }; main.Show(); Pump(300);
        T Part<T>(string n) where T : class => (T)main.FindName(n);
        int start = model.Profiles.Count; Is("one test profile", start == 1);
        var alpha = model.Profiles[0]; main.Open(alpha); Pump(150); foreach (var x in All<Expander>(main)) x.IsExpanded = true; Pump(150);
        Is("one profile: no position and no move buttons", Btn(main, "Move up") is null && Btn(main, "Move down") is null && !alpha.CanMove);
        Is("Back is a button with a border", Part<Button>("Back").BorderThickness.Left > 0);

        // "WindowTests <folder> <part> <parts>" checks only the languages, so that the parts can run at the same time.
        if (a.Length > 1) { Languages(int.Parse(a[1]), int.Parse(a[2])); Console.WriteLine(bad == 0 ? "ALL PASSED" : $"{bad} FAILED"); Environment.Exit(bad); }
        void Languages(int part, int parts)
        {
        // Each language: every view changes at once, no English text stays, and no text is cut off at the smallest width.
        main.Width = main.MinWidth; main.Height = 900; var keys = L.Read("de").Keys.ToHashSet(); var ask = typeof(MainWindow).GetMethod("ShowSettings", BindingFlags.NonPublic | BindingFlags.Instance);
        var trouble = new List<string>(); int seen = 0; UIElement[] views = [Part<UIElement>("ListView"), Part<UIElement>("DetailView"), Part<UIElement>("SettingsView"), Part<UIElement>("AboutView")];
        main.Open(alpha); Pump(100); foreach (var x in All<Expander>(main)) x.IsExpanded = true;
        foreach (var (code, _) in L.All.Where((_, n) => n % parts == part))
        {
            L.Use(code); Theme.Start("dark"); var words = L.Read(code); Refuse(alpha);
            for (int i = 0; i < views.Length; i++)
            {
                foreach (var v in views) v.Visibility = v == views[i] ? Visibility.Visible : Visibility.Collapsed; Pump(40); Scan((FrameworkElement)main.Content, code + " view " + i);
                if (code is "de" or "ja" or "fi" or "el" or "en" or "ga" or "hu") Save((FrameworkElement)main.Content, Path.Combine(shots, $"lang-{code}-{i}.png"));
            }
            small.Show(); Pump(60); Scan((FrameworkElement)small.Content, code + " small"); if (code is "de" or "ja") Save((FrameworkElement)small.Content, Path.Combine(shots, $"lang-{code}-small.png")); small.Hide();
            void Scan(FrameworkElement root, string where)
            {
                foreach (var t in All<TextBlock>(root).Where(t => t.IsVisible && t.Text.Length > 1))
                {
                    seen++; if (code != "en" && keys.Contains(t.Text) && words[t.Text] != t.Text) trouble.Add($"{where}: English \"{t.Text}\"");
                    for (DependencyObject? x = t; x is FrameworkElement e && x is not ScrollViewer; x = VisualTreeHelper.GetParent(x)) if (System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(e) is { } clip && !clip.Bounds.IsEmpty && e.ActualWidth - clip.Bounds.Width > 1) { trouble.Add($"{where}: cut \"{t.Text}\" in {e.GetType().Name} {e.ActualWidth:0}>{clip.Bounds.Width:0}"); break; }
                }
            }
        }
        L.Use("en"); foreach (string t in trouble.Distinct().Take(60)) Console.WriteLine("      " + t); Is($"languages, part {part + 1} of {parts}: {seen} texts, {trouble.Count} problems", trouble.Count == 0 && seen > 500);
        Is("Windows languages", new[] { "zh-CN zh-Hans", "zh-TW zh-Hant", "zh-HK zh-Hant", "pt-BR pt-BR", "pt-PT pt-PT", "pt-AO pt-PT", "nn-NO nb", "nb-NO nb", "sr-Latn-RS sr-Latn", "sr-Cyrl-RS sr-Cyrl", "de-AT de", "en-US en", "ar-SA en" }.All(x => L.Match(new(x.Split(' ')[0])) == x.Split(' ')[1]));
        }

        // The question window blocks, so a timer answers it.
        string? asked = null; void Answer(string? press = null) { var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) }; t.Tick += (_, _) => { if (app.Windows.OfType<Window>().FirstOrDefault(w => w.Owner == main) is { } q) { t.Stop(); asked = string.Join(" ", All<TextBlock>(q).Select(x => x.Text)); if (press is not null) Btn(q, press)!.RaiseEvent(new(Button.ClickEvent)); else q.Close(); } }; t.Start(); }
        DataObject Dropped(params string[] f) => new(DataFormats.FileDrop, f.Select(x => Path.Combine(src, x)).ToArray());
        var hint = Part<Border>("DropHint");
        Drag(DragDrop.PreviewDragOverEvent, main, Dropped("Beta.ovpn"), new(100, 100)); Is("the window shows that it accepts the file", hint.IsVisible); Save((FrameworkElement)main.Content, Path.Combine(shots, "drop.png"));
        Drag(DragDrop.PreviewDragLeaveEvent, main, Dropped("Beta.ovpn"), new(-5, 100)); Is("the sign goes when the file leaves", !hint.IsVisible);
        Drag(DragDrop.PreviewDragOverEvent, main, new DataObject(DataFormats.FileDrop, new[] { "x.txt" }), new(100, 100)); Is("another file type is not accepted", !hint.IsVisible);
        Drag(DragDrop.PreviewDropEvent, Part<TextBox>("LogText"), Dropped("Beta.ovpn", "Gamma.ovpn"), new(5, 5)); Pump(300); Is("two dropped files are added, also over a text field", model.Profiles.Count == 3);
        Answer(); Drag(DragDrop.PreviewDropEvent, main, Dropped("Copy.ovpn"), new(100, 100)); Pump(500); Is("the app asks before a duplicate, and names the profile", model.Profiles.Count == 3 && asked?.Contains("exactly the same as \u201cAlpha\u201d") == true);

        string Names() => string.Join(",", model.Profiles.Select(p => p.Name)); Is("order at start", Names() == "Alpha,Beta,Gamma");
        var cards = Part<ItemsControl>("Cards"); var dragged = typeof(MainWindow).GetField("_dragged", BindingFlags.NonPublic | BindingFlags.Instance)!; var card = new DataObject("AmlutoConnector.Card", "x");
        FrameworkElement At(int i) => (FrameworkElement)cards.ItemContainerGenerator.ContainerFromIndex(i); Pump(200);
        dragged.SetValue(main, alpha); Drag(DragDrop.PreviewDragOverEvent, At(2), card, new(50, At(2).ActualHeight - 4)); Is("a line shows the new place", model.Profiles[2].LineBelow && alpha.Dragged && !model.Profiles[1].LineAbove); Save((FrameworkElement)main.Content, Path.Combine(shots, "order.png"));
        Drag(DragDrop.PreviewDropEvent, At(2), card, new(50, At(2).ActualHeight - 4)); Is("a card moves to the end", Names() == "Beta,Gamma,Alpha");
        dragged.SetValue(main, alpha); Pump(100); Drag(DragDrop.PreviewDropEvent, At(1), card, new(50, 3)); Is("a card moves to the middle", Names() == "Beta,Alpha,Gamma"); dragged.SetValue(main, null); foreach (var v in model.Profiles) v.ShowDrag(false, false, false);
        Is("the order is saved", new AppModel().Profiles.Select(p => p.Name).SequenceEqual(["Beta", "Alpha", "Gamma"]));
        main.Open(alpha); Pump(100); Is("middle: both move buttons and the position", Btn(main, "Move up") is not null && Btn(main, "Move down") is not null && alpha.Position == "Position 2 of 3");
        Press(Btn(main, "Move up")!); Is("top: no Move up", Btn(main, "Move up") is null && Btn(main, "Move down") is not null && alpha.Position == "Position 1 of 3");
        Press(Btn(main, "Move down")!); Press(Btn(main, "Move down")!); Is("bottom: no Move down", Btn(main, "Move down") is null && Btn(main, "Move up") is not null); Press(Btn(main, "Move up")!); Press(Btn(main, "Move up")!);

        Is("at first the user name is saved and the password is not", alpha.SaveUser && !alpha.SavePassword);
        model.Settings.For(alpha.Profile.Id).UserName = "anna"; alpha.SaveUser = false; Is("save user name off removes it", alpha.UserName == "" && !alpha.SaveUser);
        alpha.SavePassword = true; Is("save password forces save user name", alpha.SaveUser && !alpha.CanChangeSaveUser);
        model.Settings.For(alpha.Profile.Id).UserName = "anna"; model.Vault.Save(alpha.Profile.Id, "pw"); alpha.All(); Pump(60); Is("the button says that both go", Btn(main, "Forget user name and password")?.IsEnabled == true);
        Press(Btn(main, "Forget user name and password")!); Is("forget user name removes both", !alpha.HasUser && !alpha.HasSaved && Btn(main, "Forget user name")?.IsEnabled == false);
        model.Vault.Save(alpha.Profile.Id, "pw"); alpha.SavePassword = false; Is("save password off removes the password", !alpha.HasSaved && alpha.CanChangeSaveUser);
        main.Open(alpha); Pump(80); var optUser = Part<TextBox>("OptUser"); var optPass = Part<PasswordBox>("OptPass"); void Type(string x) => optUser.SetCurrentValue(TextBox.TextProperty, x);   // as the keyboard does
        Type(""); Press(Btn(main, "Save sign-in")!); Is("a sign-in needs a user name", !alpha.HasUser && Part<TextBlock>("OptNote").IsVisible);
        Type("ben"); optPass.Password = "one"; Press(Btn(main, "Save sign-in")!); Is("options save a sign-in without a connection", alpha.UserName == "ben" && model.Vault.Get(alpha.Profile.Id) == "one" && alpha.SavePassword && optPass.Password == "" && !alpha.ShowPassword); Pump(1900);
        var dots = Part<TextBlock>("Dots"); main.Activate(); optUser.Focus(); Pump(60); Is("dots show the saved password", dots.IsVisible && optPass.Password == ""); Save((FrameworkElement)main.Content, Path.Combine(shots, "dots.png")); void Focus(bool on) { if (on) optPass.Focus(); else optUser.Focus(); Pump(60); }
        Focus(true); Is("the dots go when the field has the focus", !dots.IsVisible && optPass.IsKeyboardFocused); Focus(false); Is("the dots come back, and the password stays", dots.IsVisible && model.Vault.Get(alpha.Profile.Id) == "one"); Focus(true); optPass.Password = "x"; Focus(false); Is("a typed password stays in the field", !dots.IsVisible && optPass.Password == "x");
        optPass.Password = "two"; Press(Btn(main, "Save sign-in")!); Is("options change the password", model.Vault.Get(alpha.Profile.Id) == "two"); Pump(1900); Type("bob"); Press(Btn(main, "Save sign-in")!); Is("an empty password keeps the saved one", alpha.UserName == "bob" && model.Vault.Get(alpha.Profile.Id) == "two"); Save((FrameworkElement)main.Content, Path.Combine(shots, "signin-options.png"));
        alpha.SavePassword = false; alpha.ForgetUser(); Pump(60); Is("the fields are empty after forget", optUser.Text == "" && !dots.IsVisible);
        var gamma = model.Profiles.Single(p => p.Name == "Gamma"); Is("a profile can forbid a saved password", !gamma.SavePassword && !gamma.CanSavePassword);

        var day = DateTime.UtcNow.AddDays(-3); for (int i = 0; i < 3; i++) model.History.Add(new(alpha.Profile.Id, day.AddDays(i), 4000 + i, 5_000_000 * (i + 1), 900_000));
        Directory.CreateDirectory(AppData.LogFolder); File.WriteAllText(VpnConnection.LogFile(alpha.Profile), "2026-01-01 00:00:01 first 203.0.113.7\n2026-01-01 00:00:02 last\n");
        main.Open(alpha); Part<Expander>("HistoryBox").IsExpanded = Part<Expander>("LogBox").IsExpanded = true; alpha.All(); Pump(150);
        Is("the history can be copied", All<Button>(main).Any(b => b.IsVisible && b.IsEnabled && System.Windows.Automation.AutomationProperties.GetName(b) == "Copy history"));
        var hist = Part<TextBox>("HistoryText"); var log = Part<TextBox>("LogText"); string before = hist.Text; Press(Part<Button>("SortHistory")); Is("history changes its order", before.Split('\n').Reverse().SequenceEqual(hist.Text.Split('\n')) && before.Contains('\n'));
        Is("log starts with the oldest line", log.Text.StartsWith("2026-01-01 00:00:01")); Press(Part<Button>("SortLog")); Is("log changes its order", log.Text.StartsWith("2026-01-01 00:00:02"));
        string Share() => (string)typeof(MainWindow).GetMethod("LogToShare", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(main, null)!;
        Is("the log export hides addresses", Share().Contains("[address]") && !Share().Contains("203.0.113.7")); Part<CheckBox>("HideNames").IsChecked = false; Is("the user can export the full log", Share().Contains("203.0.113.7"));
        main.Height = 1150; Pump(150); Save((FrameworkElement)main.Content, Path.Combine(shots, "options.png")); main.Height = 660;

        foreach (string look in new[] { "light", "dark" })
        {
            Theme.Apply(look); var code = new CodeBox { Width = 330 }; var w = new Window { Content = code, SizeToContent = SizeToContent.WidthAndHeight, ShowActivated = false }; w.Show(); Pump(80);
            var ink = ((SolidColorBrush)app.Resources["Text"]).Color; int none = Pixels(code, ink); code.Text = "123456"; Pump(60); int six = Pixels(code, ink); code.Text = "123"; Pump(60); int three = Pixels(code, ink);
            Is($"code digits are visible in {look} ({none}, {three}, {six} pixels)", none == 0 && three > 100 && six > three * 1.5); code.Text = "123"; Pump(50); Save(code, Path.Combine(shots, $"code-{look}.png")); w.Close();
        }

        var mark = new ConnectorMark { Width = 200, Height = 96 }; var mw = new Window { Content = mark, ShowActivated = false, SizeToContent = SizeToContent.WidthAndHeight, DataContext = alpha }; mw.Show(); Pump(80);
        int[] Look() { var b = Picture(mark); var d = new int[b.PixelWidth * b.PixelHeight]; b.CopyPixels(d, b.PixelWidth * 4, 0); return d; }
        var rest = Look(); Pump(300); Is("the logo is still at rest", rest.SequenceEqual(Look()) && !mark.IsMoving);
        bool moves = SystemParameters.ClientAreaAnimation; void Set(Look l) => mark.SetCurrentValue(ConnectorMark.LookProperty, l);
        Set(AmlutoConnector.UI.Look.Working); int looks = 0; var last = rest; for (int i = 0; i < 6; i++) { Pump(110); var now = Look(); if (!now.SequenceEqual(last)) looks++; last = now; } Is("the light runs while the app works", moves ? looks >= 5 : looks == 0); Save(mark, Path.Combine(shots, "logo-working.png"));
        // Follow the light for two full swings. It must move in small steps, always be visible, and reach both ends.
        if (moves)
        {
            var place = typeof(ConnectorMark).GetProperty("Light", BindingFlags.NonPublic | BindingFlags.Instance)!; var run = typeof(ConnectorMark).GetField("_run", BindingFlags.NonPublic | BindingFlags.Instance)!; double most = 0, least = 1, top = 0, prior = -1, at = 0; int empty = 0;
            for (var w = System.Diagnostics.Stopwatch.StartNew(); w.ElapsedMilliseconds < 9000;) { Pump(15); double x = (double)place.GetValue(mark)!, t = (double)run.GetValue(mark)!; if (prior >= 0 && t > at) most = Math.Max(most, Math.Abs(x - prior) / (t - at)); prior = x; at = t; least = Math.Min(least, x); top = Math.Max(top, x); }
            for (double t = 4.0; t < 9; t += .1) { run.SetValue(mark, t); mark.GetType().GetMethod("Draw", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(mark, null); Pump(1); if (Look().SequenceEqual(rest)) empty++; }
            Is($"the light loops without a jump (fastest {most:0.00} of the band in one second, {least:0.00} to {top:0.00}, {empty} empty pictures)", most < .8 && least < .02 && top > .98 && empty == 0);
        }
        (double Big, double Side) Watch(int ms) { double big = 1, side = 0; for (int t = 0; t < ms; t += 15) { Pump(12); big = Math.Max(big, mark.Zoom); side = Math.Max(side, Math.Abs(mark.Shift)); } return (big, side); }
        Set(AmlutoConnector.UI.Look.On); var on = Watch(1500); Is($"connected: the logo pops and does not shake ({on.Big:0.00}, {on.Side:0})", !moves || on.Big > 1.06 && on.Side == 0); Is("then it is still", !mark.IsMoving && mark.Zoom == 1); Save(mark, Path.Combine(shots, "logo-on.png")); var green = Look();
        Set(AmlutoConnector.UI.Look.Bad); var fail = Watch(1100); Is($"failed: the logo shakes and does not pop ({fail.Big:0.00}, {fail.Side:0})", !moves || fail.Side > 10 && fail.Big == 1); Is("then it is still, in another colour", !mark.IsMoving && mark.Shift == 0 && !green.SequenceEqual(Look())); Save(mark, Path.Combine(shots, "logo-bad.png"));
        Set(AmlutoConnector.UI.Look.Off); Pump(900); Is("the colour goes away", rest.SequenceEqual(Look()) && !mark.IsMoving);
        Set(AmlutoConnector.UI.Look.Working); Pump(300); mw.Hide(); Pump(80); Is("a hidden logo does not move", !mark.IsMoving); Set(AmlutoConnector.UI.Look.On); mw.Show(); Pump(60); Is("a window that opens shows the state immediately", !mark.IsMoving && green.SequenceEqual(Look())); Set(AmlutoConnector.UI.Look.Off); Pump(900);
        Is("the logo gives the status", mark.ToolTip as string == "Not connected"); mw.Close();

        // A real start of OpenVPN with a server that does not exist, so it stays in "connecting".
        alpha.SaveUser = false; main.Open(alpha); model.Toggle(alpha, main); Pump(300); var big = Part<ConnectorMark>("Mark"); var asks = big.Look; Pump(700); Is($"the logo is still while the user must type ({asks})", alpha.ShowSignIn && asks == AmlutoConnector.UI.Look.Waiting && big.Look == asks && !big.IsMoving);
        alpha.SignIn("anna", "pw", "123456"); Pump(1500); Is($"the light runs while the app connects ({alpha.State}, {alpha.Status}, {big.Look}, moving {big.IsMoving}, {alpha.IsWorking})", alpha.IsWorking && big.Look == AmlutoConnector.UI.Look.Working && big.IsMoving == moves && alpha.Status.StartsWith("Connecting")); Save((FrameworkElement)main.Content, Path.Combine(shots, "connecting.png"));
        Pump(1500); int lines; using (var lf = new StreamReader(new FileStream(VpnConnection.LogFile(alpha.Profile), FileMode.Open, FileAccess.Read, FileShare.ReadWrite))) lines = lf.ReadToEnd().Split('\n').Length; Is($"a server name that nobody knows does not fill the log ({lines} lines)", lines is > 5 and < 100);
        Is("the user name was not saved", !alpha.HasUser && !File.ReadAllText(Path.Combine(work, "data", "settings.json")).Contains("anna")); alpha.Disconnect(); for (int i = 0; i < 100 && alpha.IsActive; i++) Pump(50); Is("cancel stops it", !alpha.IsActive && big.Look != AmlutoConnector.UI.Look.Working);

        Is("on top is off at first", !main.Topmost); model.Settings.OnTop = true; model.All(); Is("on top works without a connection", main.Topmost && model.KeepOnTop); main.WindowState = WindowState.Maximized; Pump(150); bool full = main.Topmost; model.All(); Is("a maximized window is not on top", !full && !main.Topmost); main.WindowState = WindowState.Normal; Pump(150); Is("on top comes back with the normal size", main.Topmost);
        {   // After a drop the user must see the app and the question for a new code again.
            var field = typeof(ProfileVm).GetField("_c", BindingFlags.NonPublic | BindingFlags.Instance)!; var earlier = field.GetValue(alpha); var vpn = new VpnConnection(); field.SetValue(alpha, vpn); var tops = new List<string>();
            foreach (var state in new[] { VpnState.Connecting, VpnState.Connected, VpnState.Reconnecting, VpnState.NeedsSignIn, VpnState.Reconnecting, VpnState.Connected })
            { typeof(VpnConnection).GetProperty("State")!.SetValue(vpn, state); model.All(); Pump(30); tops.Add($"{state} {main.Topmost}"); }
            // The window of another program covers the app, as a browser does while the VPN is on.
            using (var cover = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("powershell.exe", "-NoProfile -Command \"Add-Type -AssemblyName System.Windows.Forms; $f = New-Object Windows.Forms.Form; $f.WindowState = 'Maximized'; $f.Text = 'cover'; $t = New-Object Windows.Forms.Timer; $t.Interval = 8000; $t.add_Tick({ $f.Close() }); $t.Start(); $f.add_Shown({ $f.Activate() }); [void]$f.ShowDialog()\"") { CreateNoWindow = true })!)
            {
                IntPtr mine = new System.Windows.Interop.WindowInteropHelper(main).Handle, other = IntPtr.Zero; for (int i = 0; i < 60 && other == IntPtr.Zero; i++) { Pump(100); cover.Refresh(); other = cover.MainWindowHandle; }
                Pump(500); int a0 = PlaceOf(mine), b0 = PlaceOf(other); string seen = $"at first app {a0}, other {b0}, real top {(GetWindowLong(mine, -20) & 8) != 0}";
                foreach (var state in new[] { VpnState.Reconnecting, VpnState.NeedsSignIn }) { typeof(VpnConnection).GetProperty("State")!.SetValue(vpn, state); model.StateChanged(alpha); Pump(200); seen += $"; {state}: app {PlaceOf(mine)}, other {PlaceOf(other)}, real top {(GetWindowLong(mine, -20) & 8) != 0}"; }
                Is($"after a drop the app is in front of the window of another program ({seen})", other != IntPtr.Zero && PlaceOf(mine) < PlaceOf(other)); if (!cover.HasExited) cover.Kill();
                typeof(VpnConnection).GetProperty("State")!.SetValue(vpn, VpnState.Connected); model.All();
            }
            field.SetValue(alpha, earlier); alpha.All(); model.All();
            Is($"the window is on top in each state but Connected ({string.Join(", ", tops)})", tops.All(x => x.EndsWith("True") != x.StartsWith("Connected")) && main.Topmost);
        }
        small.Open(); Pump(150); Is("the small window has a Close button", Named(small, "Close") is not null); small.RaiseDeactivated(); Is("the small window stays open", small.IsVisible); Save((FrameworkElement)small.Content, Path.Combine(shots, "small.png"));
        Press(Named(small, "Close")!); Is("Close hides it", !small.IsVisible);
        model.Settings.OnTop = false; model.All(); Is("on top goes off", !main.Topmost); small.Open(); Pump(100); small.RaiseDeactivated(); Is("without the setting the small window goes away", !small.IsVisible);
        // The menu of the tray icon.
        string ran = ""; ContextMenu Menu() => TrayMenu.Make(model, p => ran = p.Name, () => ran = "open", () => ran = "settings", () => ran = "about", () => ran = "quit");
        string themeNow = model.Settings.Theme; foreach (string look in new[] { "light", "dark" })
        {
            Theme.Apply(look); var tm = Menu(); var time = System.Diagnostics.Stopwatch.StartNew(); TrayMenu.Show(tm); Pump(20); Console.WriteLine($"      menu opens in {time.ElapsedMilliseconds} ms"); Pump(250);
            var names = tm.Items.OfType<MenuItem>().Select(System.Windows.Automation.AutomationProperties.GetName).ToArray();
            Is($"{look}: the tray menu shows every profile and the four commands", tm.IsOpen && names.SequenceEqual(new[] { "Amluto Connector" }.Concat(model.Profiles.Select(p => "Connect " + p.Name)).Concat(new[] { "Open", "Settings", "About", "Quit" })));
            Is($"{look}: a click outside will close it", System.Windows.Input.Mouse.Captured is DependencyObject held && (held == tm || tm.IsAncestorOf(held)));
            var back2 = All<Border>(tm).First(b => b.CornerRadius.TopLeft == 10); Is($"{look}: the menu has the colours of the theme", ((SolidColorBrush)back2.Background).Color == (Color)ColorConverter.ConvertFromString(Theme.Colours(look == "dark")[0]));
            ((MenuItem)tm.Items[2]).Focus(); Pump(60); Save(tm, Path.Combine(shots, $"menu-{look}.png"));
            tm.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(tm), 0, System.Windows.Input.Key.Escape) { RoutedEvent = System.Windows.Input.Keyboard.KeyDownEvent }); Pump(300); Is($"{look}: Escape closes it", !tm.IsOpen);
        }
        Theme.Apply(themeNow); var cm = Menu(); foreach (var mi in cm.Items.OfType<MenuItem>().Where(x => x.IsEnabled)) { ran = ""; mi.RaiseEvent(new(MenuItem.ClickEvent)); string label = System.Windows.Automation.AutomationProperties.GetName(mi); Is($"menu: \"{label}\" does its work", label.EndsWith(ran, StringComparison.OrdinalIgnoreCase) && ran != ""); }
        // The server and the traffic of one profile.
        var pv = model.Profiles[0]; string fileText = File.ReadAllText(pv.Profile.Path); main.Open(pv); Part<Section>("OptionsBox").IsExpanded = true; Pump(150); var srv = Part<TextBox>("OptServer"); var prt = Part<TextBox>("OptPort"); string firstServer = srv.Text;
        Is("the options show the server of the profile", firstServer == pv.Profile.Text.Server && prt.Text == pv.Profile.Text.Port.ToString());
        srv.Text = "bad name; up x"; Press(Btn(main, "Save server")!); Is("a bad server is refused with a reason", Part<TextBlock>("ServerNote").IsVisible && !pv.HasOwnServer);
        srv.SetCurrentValue(TextBox.TextProperty, "new.example.com:8443"); Press(Btn(main, "Save server")!); Pump(80); Is("a server with a port is saved", srv.Text == "new.example.com" && prt.Text == "8443" && pv.ServerText == "new.example.com" && pv.PortText == "8443" && Settings.Load().For(pv.Profile.Id).Change is { Host: "new.example.com", Port: 8443 } && !Part<TextBlock>("ServerNote").IsVisible);
        var only = All<RadioButton>(main).Single(b => b.IsVisible && b.Content as string == "Only the VPN network"); only.IsChecked = true; Pump(60); Is("the traffic choice is saved", Settings.Load().For(pv.Profile.Id).Change is { Traffic: Traffic.VpnOnly, Host: "new.example.com" } && !pv.TrafficAsProfile); srv.BringIntoView(new Rect(0, 0, 10, 400)); Pump(120); Save((FrameworkElement)main.Content, Path.Combine(shots, "server.png"));
        string kept = Path.Combine(src, "kept.zip"); Backup.ExportAll([pv.Profile], model.Settings, kept); Is("the backup keeps the change", Backup.Unpack(kept, Path.Combine(src, "kept")).Info?.Profiles[0].Change is { Traffic: Traffic.VpnOnly, Port: 8443 });
        var otherVm = model.Profiles[1]; main.Open(otherVm); Pump(80); Is("another profile keeps its own choice", otherVm.TrafficAsProfile && !otherVm.HasOwnServer && pv.TrafficVpnOnly); main.Open(pv); Pump(80);
        Press(Btn(main, "Use the original")!); pv.TrafficAsProfile = true; Pump(60); Is("the original server comes back", pv.ServerText == firstServer && Settings.Load().For(pv.Profile.Id).Change is null && File.ReadAllText(pv.Profile.Path) == fileText);
        // OpenVPN is missing, too old or stopped. The app looks again each 3 seconds, and here OpenVPN is ready.
        var real = model.Install; Part<Button>("Back").RaiseEvent(new(Button.ClickEvent)); Pump(60);
        model.Use(real with { State = InstallState.Missing, Version = null, HasConnect = true }); Pump(60); Is("both windows can say that OpenVPN is missing", Btn(main, "Get OpenVPN") is not null && All<TextBlock>(main).Any(t => t.IsVisible && t.Text.Contains("different program"))); Save((FrameworkElement)main.Content, Path.Combine(shots, "missing.png"));
        small.Open(); Pump(120); Is("the small window has the same button", Btn(small, "Get OpenVPN") is not null); Save((FrameworkElement)small.Content, Path.Combine(shots, "missing-small.png")); small.Away();
        model.Use(real with { State = InstallState.Stopped }); Pump(60); Is("a stopped service offers a start, not a download", Btn(main, "Start the service") is not null && Btn(main, "Get OpenVPN") is null);
        model.Use(real with { State = InstallState.TooOld, Version = new(2, 6, 1) }); Pump(60); Is("an old version is named", All<TextBlock>(main).Any(t => t.IsVisible && t.Text.Contains("version 2.6.1")));
        // Hides HKEY_LOCAL_MACHINE from this test program only, so the real check finds no OpenVPN. Nothing on the PC changes.
        using (var empty = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\AmlutoConnectorTest", true, Microsoft.Win32.RegistryOptions.Volatile))
        {
            var sw = All<SwitchBox>(main).First(b => b.IsVisible && System.Windows.Automation.AutomationProperties.GetName(b) == "Connect " + model.Profiles[0].Name);
            Is("hide OpenVPN from the test", RegOverridePredefKey(unchecked((IntPtr)(int)0x80000002), empty.Handle.DangerousGetHandle()) == 0);
            try
            {
                Is("the real check finds no OpenVPN", OpenVpnInstall.Check().State == InstallState.Missing); model.CheckInstall(); asked = null; Answer(); var clock = System.Diagnostics.Stopwatch.StartNew();
                ((System.Windows.Automation.Provider.IToggleProvider)System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(sw)).Toggle(); Pump(400);
                Is("a click on connect explains that OpenVPN is missing", asked?.Contains("free OpenVPN community program") == true && clock.ElapsedMilliseconds < 2500); Is("after the question is closed the switch is off", !model.Profiles[0].IsActive && sw.IsChecked == false);
            }
            finally { RegOverridePredefKey(unchecked((IntPtr)(int)0x80000002), IntPtr.Zero); }
        }
        model.CheckInstall(); Is("a new look finds OpenVPN", !model.HasProblem); model.Use(real with { State = InstallState.TooOld, Version = new(2, 6, 1) });
        bool ready = false; model.Ready += () => ready = true; Pump(3600); Is("the message goes away by itself", !model.HasProblem && ready && Btn(main, "Get OpenVPN") is null);
        small.Message(1); Pump(300); Is($"a message shows without taking the focus (visible {small.IsVisible}, message {small.IsMessage}, active {small.IsActive}, main active {main.IsActive})", small.IsVisible && small.IsMessage && !small.IsActive); small.RaiseDeactivated(); Is("it stays when another window is used", small.IsVisible); Pump(1400); Is("then it goes away", !small.IsVisible || small.IsMouseOver);
        {
            var ask = model.Profiles[0]; var field = typeof(ProfileVm).GetField("_c", BindingFlags.NonPublic | BindingFlags.Instance)!; var earlier = field.GetValue(ask); var vpn = new VpnConnection(); field.SetValue(ask, vpn);
            var put = typeof(VpnConnection).GetProperty("State")!; put.SetValue(vpn, VpnState.NeedsSignIn); model.All(); small.Away(); small.Message(1); Pump(2600); bool waits = small.IsVisible;
            put.SetValue(vpn, VpnState.Connected); model.All(); Pump(1600); Is($"the small window stays while it asks for a code, and goes away after that ({waits}, {small.IsVisible})", waits && !small.IsVisible);
            field.SetValue(ask, earlier); ask.All(); model.All();
        }
        main.ShowSettings(); Pump(80); var sec = Part<TextBlock>("Seconds"); Is("the message is 5 seconds at first", sec.Text == "5 s"); for (int i = 0; i < 7; i++) Named(main, "Less time")!.RaiseEvent(new(Button.ClickEvent)); Is("0 is off", sec.Text == "Off" && model.Settings.MessageSeconds == 0); Press(Named(main, "More time")!); Is("the time is saved", sec.Text == "1 s" && Settings.Load().MessageSeconds == 1);
        typeof(MainWindow).GetMethod("SettingsClick", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(main, [main, new RoutedEventArgs()]); Pump(150); Save((FrameworkElement)main.Content, Path.Combine(shots, "settings-dark.png")); Theme.Apply("light"); Pump(150); Save((FrameworkElement)main.Content, Path.Combine(shots, "settings-light.png"));
        foreach (string look in new[] { "light", "dark" }) { Theme.Apply(look); main.Height = 900; main.ShowAbout(); Pump(200); Save((FrameworkElement)main.Content, Path.Combine(shots, $"about-{look}.png")); main.ShowSettings(); Pump(100); Save((FrameworkElement)main.Content, Path.Combine(shots, $"settings-{look}.png")); main.Open(alpha); foreach (string b in new[] { "OptionsBox", "HistoryBox", "LogBox" }) Part<Expander>(b).IsExpanded = false; Pump(100); Save((FrameworkElement)main.Content, Path.Combine(shots, $"closed-{look}.png")); }
        main.ShowAbout(); Pump(100); Is("About shows the version", Part<TextBlock>("AppVersion").Text == "Version " + typeof(MainWindow).Assembly.GetName().Version!.ToString(3) && Part<TextBlock>("VpnVersion").Text.StartsWith("Uses OpenVPN 2."));
        Is("About shows the app icon and the Amluto logo", Part<Image>("AppIcon") is { ActualWidth: > 50, Source: BitmapSource { PixelWidth: 256 } } && Part<Image>("Logo").ActualWidth > 80);
        Press(Btn(main, "Check for updates")!); for (int i = 0; i < 200 && !Part<Button>("CheckNow").IsEnabled; i++) Pump(50); Console.WriteLine("      update check says: " + Part<TextBlock>("UpdateText").Text); Is("the update check answers", Part<Button>("CheckNow").IsEnabled && !Part<TextBlock>("UpdateText").Text.StartsWith("Asking"));
        Is("the report link has no private data", !Links.Report("1", "2").Contains(Environment.UserName, StringComparison.OrdinalIgnoreCase) && Links.Report("1", "2").StartsWith("https://github.com/amluto-solutions/connector/issues/new?"));

        // Keyboard, screen reader and a scale of 200 %. A screen of 1920 x 1080 then has 960 x 516 units without the taskbar.
        string profile = "client\nremote vpn.example.com 1194\n", given = "https://h.example/token"; var normal = Theme.Screen; Theme.Screen = () => new(0, 0, 960, 516); alpha.SaveUser = true;
        void Works(string what, Window w) { var f = Access.Faults(w, Pump); foreach (string x in f.Distinct().Take(12)) Console.WriteLine("      " + x); Is($"keyboard and screen reader: {what} ({Access.Count} controls)", f.Count == 0); }
        var told = new List<string>(); Live.Said += told.Add;
        var low = new MainWindow(model); low.Show(); Pump(200); Is($"at 200 % the window fits on a small screen ({low.ActualHeight} units)", low.ActualHeight <= 516);
        var broken = Btn(low, "Settings")!; broken.IsTabStop = false; broken.Content = ""; Pump(50); var found = Access.Faults(low, Pump); Is($"the check itself finds a broken button ({found.Count} faults)", found.Any(x => x.StartsWith("no name")) && found.Any(x => x.StartsWith("the Tab key"))); broken.IsTabStop = true; broken.Content = "Settings"; Pump(50);
        Works("profiles", low); low.Open(alpha); Pump(100); foreach (var x in All<Expander>(low)) if (x.IsVisible) x.IsExpanded = true; Pump(200); Works("one profile, all sections open", low); Save((FrameworkElement)low.Content, Path.Combine(shots, "scale-200.png"));
        low.ShowSettings(); Pump(100); foreach (var x in All<Expander>(low)) if (x.IsVisible) x.IsExpanded = true; Pump(200); Works("settings", low); low.ShowAbout(); Pump(100); Works("about", low);
        model.Toggle(alpha, low); low.Open(alpha); Pump(500); Works($"sign-in ({alpha.Status})", low); low.Hide(); small.Open(); Pump(200); Works("small window with the sign-in", small); Is($"at 200 % the small window fits ({small.ActualHeight:0} units)", small.ActualHeight <= 500 && small.Top >= 0); small.Away();
        alpha.Disconnect(); for (int i = 0; i < 100 && alpha.IsActive; i++) Pump(50); Theme.Screen = normal;

        // OpenVPN refused this Windows user. The button explains it first, and connects after an administrator said yes.
        int questions = 0; var reply = ApprovalResult.Refused; var realAsk = UserApproval.Ask; UserApproval.Ask = () => { questions++; return Task.FromResult(reply); };
        main.Show(); Is("no approval button in normal use", Btn(main, "Allow this user") is null); Refuse(alpha); main.Open(alpha); Pump(100); Works("a user that needs approval", main); Save((FrameworkElement)main.Content, Path.Combine(shots, "approval.png"));
        void Approve(string? press) { asked = null; Answer(press); Press(Btn(main, "Allow this user")!); Pump(300); }
        Approve(null); Is("the question explains what the group can do", asked?.Contains("any VPN profile") == true && asked.Contains(UserApproval.Group) && questions == 0);
        Approve("Allow this user"); Is("a no in the Windows question changes nothing", questions == 1 && alpha.NeedsApproval && !alpha.IsActive);
        reply = ApprovalResult.Failed; asked = null; Answer("Allow this user"); var later = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) }; later.Tick += (_, _) => { if (app.Windows.OfType<Window>().FirstOrDefault(w => w.Owner == main) is { } q) { later.Stop(); asked = string.Join(" ", All<TextBlock>(q).Select(x => x.Text)); q.Close(); } }; later.Start(); Press(Btn(main, "Allow this user")!); Pump(600); Is("an error of Windows gives a clear text", asked?.Contains("could not add the user") == true);
        reply = ApprovalResult.Allowed; Approve("Allow this user"); Is("after the approval it connects at once", questions == 3 && alpha.IsActive && !alpha.NeedsApproval); alpha.Disconnect(); for (int i = 0; i < 100 && alpha.IsActive; i++) Pump(50); UserApproval.Ask = realAsk;
        Is("only the refusal of the service asks for approval", UserApproval.IsNeeded(0x20000001, "0x20000001 You have specified a config file location (a relative to b) that requires admin approval. This error may be avoided") && !UserApproval.IsNeeded(0x20000001, "GetStartupData") && !UserApproval.IsNeeded(5, "admin approval"));
        Is("only a person can be allowed, not a group", UserApproval.Allow("S-1-1-0", "x") == 87 && UserApproval.Allow("S-1-5-32-545", "x") == 87 && UserApproval.Allow("nonsense", "x") == 87);

        // A profile from a web link. A timer works in the question window, because that window blocks.
        var said = new List<string>(); List<string>? linkFaults = null;
        void Link(params string[] texts)
        {
            int step = 0; var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) }; t.Tick += (_, _) =>
            {
                if (app.Windows.OfType<Window>().FirstOrDefault(w => w.IsVisible && w.Owner == main) is not { } w) { t.Stop(); return; }
                asked = string.Join("\n", All<TextBlock>(w).Where(x => x.IsVisible).Select(x => x.Text)); if (step > 0) said.Add(asked);
                if (step == texts.Length) { t.Stop(); if (Btn(w, "Get the profile") is not null) { linkFaults = Access.Faults(w, Pump); Save((FrameworkElement)w.Content, Path.Combine(shots, "web-link.png")); w.Close(); } return; }
                All<TextBox>(w).First().Text = texts[step++]; Btn(w, "Get the profile")?.RaiseEvent(new(Button.ClickEvent));
            }; t.Start(); Press(Btn(main, "Add from a web link")!); Pump(200);
        }
        int answers = 0; main.Show(); typeof(MainWindow).GetMethod("BackClick", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(main, [main, new RoutedEventArgs()]); Pump(100);
        WebImport.Connection = () => new Web(() => new(answers++ == 0 ? System.Net.HttpStatusCode.Gone : System.Net.HttpStatusCode.OK) { Content = new System.Net.Http.StringContent(profile) });
        told.Clear(); int had = model.Profiles.Count; Link("http://h.example/x", given); Is("a web link: a wrong link and a refused link give a clear text", said.Count == 2 && said[0].Contains("cannot use this link") && said[1].Contains("410") && model.Profiles.Count == had);
        Is($"a screen reader gets each new text ({told.Count})", told.Any(x => x.Contains("cannot use this link")) && told.Any(x => x.StartsWith("Asking")) && told.Any(x => x.Contains("410")));
        told.Clear(); main.Open(alpha); Part<Expander>("OptionsBox").IsExpanded = true; Pump(100); Part<TextBox>("OptUser").SetCurrentValue(TextBox.TextProperty, ""); Press(Btn(main, "Save sign-in")!); Is("a screen reader gets the error in the options", told.Contains("Type the user name first.")); typeof(MainWindow).GetMethod("BackClick", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(main, [main, new RoutedEventArgs()]); Pump(80);
        foreach (string x in linkFaults ?? ["no window"]) Console.WriteLine("      " + x); Is("keyboard and screen reader: web link", linkFaults is { Count: 0 });
        Link("openvpn://import-profile/" + given); var web = model.Profiles.FirstOrDefault(p => p.Name == "h.example"); Is("a web link adds the profile", model.Profiles.Count == had + 1 && web is not null && File.ReadAllText(web.Profile.Path) == profile);
        Is("the link is in no file of the app", !Directory.GetFiles(Path.Combine(work, "data"), "*", SearchOption.AllDirectories).Any(f => File.ReadAllText(f).Contains("token")) && Directory.GetDirectories(Path.Combine(work, "data"), "import-*").Length == 0); if (web is not null) model.Delete(web);

        // Everything goes out to a zip, the app becomes empty, and everything comes back.
        model.Settings.For(alpha.Profile.Id).Name = "Home & away"; model.Settings.For(alpha.Profile.Id).UserName = "anna"; alpha.SaveUser = true; alpha.AutoConnect = true; string was = Names(); int first = model.Profiles.IndexOf(alpha);
        string all = Path.Combine(src, "all.zip"); Backup.ExportAll(model.Profiles.Select(p => p.Profile).ToList(), model.Settings, all);
        foreach (string d in Directory.GetDirectories(user)) Directory.Delete(d, true); foreach (var p in model.Profiles.ToList()) { if (File.Exists(p.Profile.Path)) File.Delete(p.Profile.Path); model.Settings.Profiles.Remove(p.Profile.Id); } model.Settings.AutoConnectId = null; model.Settings.Order.Clear(); model.FindProfiles(); Is("the app is empty", model.IsEmpty);
        Answer(); Drag(DragDrop.PreviewDropEvent, main, Dropped("all.zip"), new(100, 100)); Pump(600); var back = model.Profiles.FirstOrDefault(p => p.Name == "Home & away");
        Is("a dropped backup brings back all profiles in order", Names() == was && model.Profiles.IndexOf(back!) == first && asked?.Contains("Added: 3 of 3") == true); Is("with user name and automatic connection", back is { UserName: "anna", AutoConnect: true } && !back.HasSaved);
        Is("no key files stay in the import folder", Directory.GetDirectories(Path.Combine(work, "data"), "import-*").Length == 0);
        // The same profile for a second user name, also through a backup.
        Answer("Add a duplicate"); Drag(DragDrop.PreviewDropEvent, main, Dropped("Copy.ovpn"), new(100, 100)); Pump(700); Is("a duplicate is added when the user wants it", model.Profiles.Count == 4); var twin = model.Profiles.Single(p => p.Name == "Copy"); twin.SetSignIn("carl", "pw3"); Is("the two have their own sign-in", back!.UserName == "anna" && twin.UserName == "carl" && !back.HasSaved && twin.HasSaved);
        string both = Path.Combine(src, "both.zip"); Backup.ExportAll(model.Profiles.Select(p => p.Profile).ToList(), model.Settings, both); Answer(); Drag(DragDrop.PreviewDropEvent, main, Dropped("both.zip"), new(100, 100)); Pump(700); Is("a backup with equal profiles adds nothing when both are here", model.Profiles.Count == 4 && asked?.Contains("Added: 0 of 4") == true);
        model.Delete(twin); Is("one of them is gone", model.Profiles.Count == 3); Answer(); Drag(DragDrop.PreviewDropEvent, main, Dropped("both.zip"), new(100, 100)); Pump(700); Is("the backup brings back the missing one", model.Profiles.Count == 4 && asked?.Contains("Added: 1 of 4") == true && model.Profiles.Count(p => p.Profile.Hash == back.Profile.Hash) == 2); model.Delete(model.Profiles.Last(p => p.Profile.Hash == back.Profile.Hash && p != back));
        Answer(); Drag(DragDrop.PreviewDropEvent, main, Dropped("all.zip"), new(100, 100)); Pump(600); Is("a second import adds nothing", model.Profiles.Count == 3 && asked?.Contains("Added: 0 of 3") == true);

        Console.WriteLine(bad == 0 ? "ALL PASSED" : $"{bad} FAILED"); Environment.Exit(bad); return bad;
    }
    static void RaiseDeactivated(this Window w) { typeof(Window).GetMethod("OnDeactivated", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(w, [EventArgs.Empty]); Pump(60); }
}
sealed class Web(Func<System.Net.Http.HttpResponseMessage> answer) : System.Net.Http.HttpMessageHandler { protected override Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage r, CancellationToken t) => Task.FromResult(answer()); }
