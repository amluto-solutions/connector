// Can a person use every window with only the keyboard, with a screen reader, and at a scale of 200 %?
using System.Windows; using System.Windows.Automation.Peers; using System.Windows.Controls; using System.Windows.Controls.Primitives; using System.Windows.Input; using System.Windows.Media;
using AmlutoConnector.UI;
static class Access
{
    static IEnumerable<DependencyObject> Tree(DependencyObject o) { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) { var c = VisualTreeHelper.GetChild(o, i); yield return c; foreach (var x in Tree(c)) yield return x; } }
    static bool InBar(DependencyObject? o) { for (; o is not null; o = VisualTreeHelper.GetParent(o)) if (o is ScrollBar) return true; return false; }
    /// <summary>Everything that a mouse can use.</summary>
    static List<Control> Uses(Window w) => Tree(w).OfType<Control>().Where(c => c is ButtonBase or TextBoxBase or PasswordBox && c.IsVisible && c.IsEnabled && !InBar(c)).ToList();
    static string About(Control c) => $"{c.GetType().Name} \"{Name(c)}\" {c.Name}";
    static string Name(Control c)
    {
        AutomationPeer? p = UIElementAutomationPeer.CreatePeerForElement(c); string n = p?.GetName() ?? "";
        if (n == "" && c.TemplatedParent is Expander e) n = UIElementAutomationPeer.CreatePeerForElement(e)?.GetName() ?? "";   // the arrow of a section: the section has the name
        return n;
    }

    public static int Count;
    public static List<string> Faults(Window w, Action<int> pump)
    {
        var faults = new List<string>(); w.Activate(); pump(80); var uses = Uses(w); if (uses.Count == 0) return ["nothing to use"]; Count = uses.Count;
        foreach (var c in uses) { string n = Name(c); if (n.Trim() == "" || n.Any(x => x is >= '\uE000' and <= '\uF8FF') || n.StartsWith("System.") || n.StartsWith("Amluto") && n.Contains("UI")) faults.Add("no name for a screen reader: " + About(c)); if (c is ButtonBase && c.FocusVisualStyle is null) faults.Add("the focus does not show: " + About(c)); }
        var seen = new HashSet<object>(); w.MoveFocus(new(FocusNavigationDirection.First));
        for (int i = 0; i < uses.Count * 2 + 10 && Keyboard.FocusedElement is UIElement at; i++)
        {
            if (!seen.Add(at)) break;
            if (at is FrameworkElement f) { f.BringIntoView(); pump(5); var r = f.TransformToAncestor(w).TransformBounds(new(f.RenderSize)); if (r.Bottom < 0 || r.Top > w.ActualHeight || r.Height < w.ActualHeight / 2 && (r.Top < -1 || r.Bottom > w.ActualHeight + 1)) faults.Add($"the focus is outside the window: {(f is Control k ? About(k) : f.Name)}"); }
            at.MoveFocus(new(FocusNavigationDirection.Next));
        }
        foreach (var c in uses.Where(c => !seen.Contains(c))) faults.Add("the Tab key does not reach: " + About(c));
        return faults;
    }
}
