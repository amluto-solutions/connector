using System.Windows;
using System.Windows.Controls;

namespace AmlutoConnector.UI;

/// <summary>A question with two buttons. The safe answer is the default, and Escape gives it.</summary>
public static class Ask
{
    public static bool Show(Window? owner, string title, string text, string yes, string? no)
    {
        var w = new Window { Title = "Amluto Connector", SizeToContent = SizeToContent.Height, Width = 380, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, FontFamily = new("Aptos, Segoe UI"), FontSize = 14,
            WindowStartupLocation = owner is { IsVisible: true } ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen, Topmost = owner is not { IsVisible: true } };
        if (owner is { IsVisible: true }) w.Owner = owner;
        w.SetResourceReference(Control.BackgroundProperty, "Back"); w.SetResourceReference(Control.ForegroundProperty, "Text");
        var p = new StackPanel { Margin = new(20) };
        p.Children.Add(new TextBlock { Text = title, Style = (Style)Application.Current.FindResource("Head"), FontSize = 18, Margin = new(0, 0, 0, 10) });
        p.Children.Add(new ScrollViewer { MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new TextBlock { Text = text } });
        var y = new Button { Content = yes, Margin = new(0, 18, 0, 0), IsDefault = no is null, IsCancel = no is null }; y.Click += (_, _) => w.DialogResult = true; p.Children.Add(y);
        if (no is not null) { var n = new Button { Content = no, Margin = new(0, 8, 0, 0), IsDefault = true, IsCancel = true, Style = (Style)Application.Current.FindResource("Main") }; p.Children.Add(n); w.Loaded += (_, _) => n.Focus(); }
        w.Content = p; w.SourceInitialized += (_, _) => Theme.Frame(w);
        return w.ShowDialog() == true;
    }
}
