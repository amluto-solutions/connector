using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;

namespace AmlutoConnector.UI;

/// <summary>
/// Makes a screen reader say a text when it changes or appears: ui:Live.Say="Assertive" on a TextBlock.
/// WPF only marks such a text. It does not tell Windows about the change, so that is done here.
/// </summary>
public static class Live
{
    public static readonly DependencyProperty SayProperty = DependencyProperty.RegisterAttached("Say", typeof(AutomationLiveSetting), typeof(Live), new(AutomationLiveSetting.Off, Start));
    public static AutomationLiveSetting GetSay(DependencyObject o) => (AutomationLiveSetting)o.GetValue(SayProperty);
    public static void SetSay(DependencyObject o, AutomationLiveSetting v) => o.SetValue(SayProperty, v);
    static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached("Text", typeof(string), typeof(Live), new(null, (o, _) => Tell((TextBlock)o)));
    /// <summary>For the tests: each text that went to the screen reader.</summary>
    public static event Action<string>? Said;

    static void Start(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        var t = (TextBlock)o; AutomationProperties.SetLiveSetting(t, (AutomationLiveSetting)e.NewValue);
        t.IsVisibleChanged += (_, _) => Tell(t); BindingOperations.SetBinding(t, TextProperty, new Binding(nameof(TextBlock.Text)) { Source = t });
    }
    static void Tell(TextBlock t)
    {
        if (!t.IsVisible || t.Text.Length == 0) return; Said?.Invoke(t.Text);
        if (AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged)) UIElementAutomationPeer.CreatePeerForElement(t)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
    /// <summary>News that no text on the screen has in this form, for example a new state of the VPN.</summary>
    public static void Tell(Window w, string text)
    {
        Said?.Invoke(text); UIElementAutomationPeer.CreatePeerForElement(w)?.RaiseNotificationEvent(AutomationNotificationKind.Other, AutomationNotificationProcessing.ImportantMostRecent, text, "AmlutoConnector.State");
    }
}
