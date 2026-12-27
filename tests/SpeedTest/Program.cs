// Measures the speed targets: open the window from the tray in less than 200 ms, and answer a click in less than 50 ms.
// Set AMLUTO_CONNECTOR_DATA and AMLUTO_CONNECTOR_PROFILES to test folders first. "Home" must exist and need a sign-in.
using System.Diagnostics; using System.Windows; using System.Windows.Threading;
using AmlutoConnector.UI;
static class P
{
    [STAThread] static int Main()
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add((ResourceDictionary)Application.LoadComponent(new Uri("/AmlutoConnector;component/UI/Styles.xaml", UriKind.Relative)));
        Theme.Start("light"); var model = new AppModel(); var main = new MainWindow(model) { ShowActivated = false }; var small = new TrayWindow(model, _ => { }) { ShowActivated = false };
        // "Loaded" comes directly after the new picture is made.
        double Time(Action a) { var s = Stopwatch.StartNew(); a(); Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Loaded); return s.Elapsed.TotalMilliseconds; }
        void Pump(int ms) { var f = new DispatcherFrame(); var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += (_, _) => { t.Stop(); f.Continue = false; }; t.Start(); Dispatcher.PushFrame(f); }
        Warm.Up(model, main, small); Pump(1000);
        double first = Time(main.Show), firstSmall = Time(small.Show); var again = new List<double>(); var click = new List<double>(); var fields = new List<double>();
        for (int i = 0; i < 10; i++) { main.Hide(); small.Hide(); Pump(30); again.Add(Time(main.Show)); }
        var home = model.Profiles.First(p => p.Name == "Home");
        for (int i = 0; i < 6; i++) { var both = Stopwatch.StartNew(); click.Add(Time(() => model.Toggle(home, main))); Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle); fields.Add(both.Elapsed.TotalMilliseconds); if (!home.ShowSignIn) throw new("no sign-in fields"); Pump(900); click.Add(Time(() => model.Toggle(home, main))); while (home.IsActive) Pump(50); }
        string L(List<double> x) => string.Join(" ", x.Select(v => v.ToString("0")));
        Console.WriteLine($"first open from tray: main {first:0} ms, small {firstSmall:0} ms\nopen again: {L(again)} ms\nclick on, click off: {L(click)} ms\nclick until the sign-in fields are ready: {L(fields)} ms");
        bool ok = first < 200 && firstSmall < 200 && again.Max() < 200 && click.Max() < 50; Console.WriteLine(ok ? "ALL TARGETS MET" : "A TARGET IS NOT MET"); Environment.Exit(ok ? 0 : 1); return 0;
    }
}
