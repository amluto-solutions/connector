using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using AmlutoConnector.Core;

namespace AmlutoConnector.UI;

/// <summary>Asks for a web link and gets the profile. The window stays open after a fault, so that the user can correct the link.</summary>
public static class WebLink
{
    /// <summary>The file in the folder, or nothing if the user stopped.</summary>
    public static string? Show(Window owner, string folder)
    {
        string? file = null; using var stop = new CancellationTokenSource(); Style Of(string n) => (Style)Application.Current.FindResource(n);
        var w = new Window { Title = "Amluto Connector", SizeToContent = SizeToContent.Height, Width = 380, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, FontFamily = new("Aptos, Segoe UI"), FontSize = 14, Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        w.SetResourceReference(Control.BackgroundProperty, "Back"); w.SetResourceReference(Control.ForegroundProperty, "Text");
        var link = new TextBox { MaxLength = 4000 }; AutomationProperties.SetName(link, L.T("Web link"));
        var note = new TextBlock { FontSize = 13, Margin = new(0, 8, 0, 0), Visibility = Visibility.Collapsed }; Live.SetSay(note, AutomationLiveSetting.Assertive);
        var get = new Button { Content = L.T("Get the profile"), Style = Of("Main"), IsDefault = true, Margin = new(0, 18, 0, 0) }; var no = new Button { Content = L.T("Cancel"), IsCancel = true, Margin = new(0, 8, 0, 0) };
        var p = new StackPanel { Margin = new(20) }; w.Content = p;
        p.Children.Add(new TextBlock { Text = L.T("Add from a web link"), Style = Of("Head"), FontSize = 18, Margin = new(0, 0, 0, 10) });
        p.Children.Add(new TextBlock { Text = L.T("Paste the link from your VPN administrator. It starts with https:// or openvpn://."), Margin = new(0, 0, 0, 10) });
        foreach (UIElement x in new UIElement[] { link, note, get, no }) p.Children.Add(x);
        void Say(string text, string colour) { note.SetResourceReference(TextBlock.ForegroundProperty, colour); note.Text = text; note.Visibility = Visibility.Visible; }
        get.Click += async (_, _) =>
        {
            if (WebImport.Parse(link.Text) is not { } address) { Say(L.T("The app cannot use this link. It must start with https:// or openvpn://import-profile/."), "Bad"); link.Focus(); return; }
            get.IsEnabled = link.IsEnabled = false; Say(L.T("Asking the server\u2026"), "Soft");
            try { file = await WebImport.GetAsync(address, folder, stop.Token); w.DialogResult = true; }
            catch (OperationCanceledException) { }
            catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException) { get.IsEnabled = link.IsEnabled = true; Say(e.Message, "Bad"); link.Focus(); }
        };
        w.Closing += (_, _) => { if (file is null) stop.Cancel(); }; w.Loaded += (_, _) => link.Focus(); w.SourceInitialized += (_, _) => Theme.Frame(w);
        return w.ShowDialog() == true ? file : null;
    }
}
