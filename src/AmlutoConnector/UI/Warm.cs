using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using AmlutoConnector.Core;

namespace AmlutoConnector.UI;

/// <summary>
/// Does the slow first-time work at start, outside the screen: it draws each window once, loads the Windows text input
/// system (about 0.4 seconds), and runs the code of a click. The first real opening and click are then fast.
/// </summary>
public static class Warm
{
    public static void Up(AppModel app, params Window[] windows)
    {
        Window? active = windows.FirstOrDefault(w => w.IsActive);
        foreach (Window w in windows.Where(w => !w.IsVisible))
        {
            var (place, bar, activate) = (w.WindowStartupLocation, w.ShowInTaskbar, w.ShowActivated);
            Outside(w); w.Show(); w.UpdateLayout(); w.Hide();
            w.ShowInTaskbar = bar; w.ShowActivated = activate;
            var a = SystemParameters.WorkArea; bool centre = place == WindowStartupLocation.CenterScreen;
            w.Left = centre ? a.Left + (a.Width - w.Width) / 2 : 0; w.Top = centre ? a.Top + (a.Height - w.Height) / 2 : 0;
        }

        // Without data, every field of the sign-in panel is visible, so all its parts are prepared.
        var panel = new SignInPanel(); var onOff = new SwitchBox { ShowsState = true, Style = (Style)Application.Current.FindResource("Switch") };
        // This profile has a command that nobody accepted, so the connection stops before it reaches OpenVPN.
        var vm = new ProfileVm(new("warm", "-", "-", false, ProfileText.Parse("up -\nauth-user-pass\nstatic-challenge x 1"), new string('0', 64)), app);
        onOff.DataContext = vm; onOff.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new System.Windows.Data.Binding(nameof(vm.IsOn)) { Mode = System.Windows.Data.BindingMode.OneWay });
        var all = new Window { Width = 360, Height = 500, WindowStyle = WindowStyle.None, Content = new StackPanel { Children = { onOff, panel, new SpeedGraph { Height = 50 } } } };
        Outside(all); all.Show();
        foreach (Control c in new Control[] { panel.User, panel.Pass, panel.Code }) c.Focus();
        _ = vm.ConnectAsync();
        all.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => { all.Close(); app.Settings.Profiles.Remove("warm"); active?.Activate(); });
    }

    static void Outside(Window w)
    {
        w.WindowStartupLocation = WindowStartupLocation.Manual; w.ShowInTaskbar = false; w.ShowActivated = false; w.Left = w.Top = -30000;
    }
}
