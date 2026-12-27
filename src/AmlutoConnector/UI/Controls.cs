using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;

namespace AmlutoConnector.UI;

/// <summary>A field for a six-digit code, drawn as six boxes.</summary>
public sealed class CodeBox : TextBox
{
    public sealed record Cell(string Text, bool Now);
    static readonly DependencyPropertyKey CellsKey = DependencyProperty.RegisterReadOnly(nameof(Cells), typeof(Cell[]), typeof(CodeBox), new(null));
    public static readonly DependencyProperty CellsProperty = CellsKey.DependencyProperty;
    public Cell[] Cells => (Cell[])GetValue(CellsProperty);

    static CodeBox() => DefaultStyleKeyProperty.OverrideMetadata(typeof(CodeBox), new FrameworkPropertyMetadata(typeof(CodeBox)));

    public CodeBox()
    {
        MaxLength = 6; Draw();
        PreviewTextInput += (_, e) => e.Handled = !e.Text.All(char.IsAsciiDigit);
        DataObject.AddPastingHandler(this, (_, e) =>   // "123 456" is common in authenticator apps
        {
            string digits = new((e.DataObject.GetData(DataFormats.UnicodeText) as string ?? "").Where(char.IsAsciiDigit).ToArray());
            e.CancelCommand(); if (digits.Length > 0) { Text = digits[..Math.Min(6, digits.Length)]; CaretIndex = Text.Length; }
        });
        IsKeyboardFocusedChanged += (_, _) => Draw();
    }
    protected override void OnTextChanged(TextChangedEventArgs e) { base.OnTextChanged(e); Draw(); }
    protected override void OnSelectionChanged(RoutedEventArgs e) { base.OnSelectionChanged(e); if (SelectionLength == 0 && CaretIndex != Text.Length) CaretIndex = Text.Length; }
    void Draw() => SetValue(CellsKey, Enumerable.Range(0, 6).Select(i => new Cell(i < Text.Length ? Text[i].ToString() : "", IsKeyboardFocused && i == Math.Min(Text.Length, 5))).ToArray());
}

/// <summary>A switch that works in the same way with mouse, keyboard and screen reader.</summary>
public sealed class SwitchBox : CheckBox
{
    /// <summary>True when the switch only shows a state. It then moves when the state changes, not when it is pressed.</summary>
    public bool ShowsState { get; set; }
    public event RoutedEventHandler? Switched;
    protected override void OnToggle() { if (!ShowsState) base.OnToggle(); Switched?.Invoke(this, new()); }
}

/// <summary>Speed of the last two minutes: a full line for download, a broken line for upload.</summary>
public sealed class SpeedGraph : FrameworkElement
{
    ProfileVm? _vm;
    public SpeedGraph()
    {
        DataContextChanged += (_, _) => { if (_vm is not null) _vm.Ticked -= InvalidateVisual; _vm = DataContext as ProfileVm; if (_vm is not null && IsLoaded) _vm.Ticked += InvalidateVisual; };
        Loaded += (_, _) => { if (_vm is not null) { _vm.Ticked -= InvalidateVisual; _vm.Ticked += InvalidateVisual; } };
        Unloaded += (_, _) => { if (_vm is not null) _vm.Ticked -= InvalidateVisual; };
    }
    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);
    protected override void OnRender(DrawingContext c)
    {
        if (_vm is null || ActualWidth < 4) return;
        c.DrawLine(new Pen((Brush)FindResource("Line"), 1), new(0, ActualHeight - .5), new(ActualWidth, ActualHeight - .5));
        double top = Math.Max(1000, _vm.Samples.Select(s => Math.Max(s.Down, s.Up)).DefaultIfEmpty().Max());
        Draw(s => s.Down, new Pen((Brush)FindResource("Accent"), 2)); Draw(s => s.Up, new Pen((Brush)FindResource("Soft"), 1.5) { DashStyle = DashStyles.Dash });
        void Draw(Func<(double Down, double Up), double> pick, Pen pen)
        {
            if (_vm.Samples.Count < 2) return;
            double step = ActualWidth / (ProfileVm.Keep - 1), x = ActualWidth - step * (_vm.Samples.Count - 1);
            var g = new StreamGeometry();
            using (var o = g.Open()) { bool first = true; foreach (var s in _vm.Samples) { var p = new Point(x, ActualHeight - 2 - pick(s) / top * (ActualHeight - 6)); if (first) o.BeginFigure(p, false, false); else o.LineTo(p, true, true); first = false; x += step; } }
            pen.Freeze(); g.Freeze(); c.DrawGeometry(null, pen, g);
        }
    }
}

/// <summary>A small picture of the window in light, dark, or both.</summary>
public sealed class ThemePicture : FrameworkElement
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind), typeof(object), typeof(ThemePicture), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public object? Kind { get => GetValue(KindProperty); set => SetValue(KindProperty, value); }

    protected override void OnRender(DrawingContext c)
    {
        double w = ActualWidth, h = ActualHeight; if (w < 20 || h < 20) return;
        c.PushClip(new RectangleGeometry(new(0, 0, w, h), 6, 6));
        string kind = Kind as string ?? "";
        if (kind != "dark") Window("light"); if (kind == "dark") Window("dark");
        if (kind == "system") { c.PushClip(Geometry.Parse(FormattableString.Invariant($"M{w * .62},0 H{w} V{h} H{w * .38} Z"))); Window("dark"); c.Pop(); }
        c.Pop();

        void Window(string look)
        {
            string[] n = Theme.Colours(look == "dark");
            c.DrawRectangle(B(0), null, new(0, 0, w, h));
            c.DrawRoundedRectangle(B(2), null, new(8, 8, w * .4, 4), 2, 2);
            for (int i = 0; i < 2; i++)
            {
                double y = 18 + i * 19;
                c.DrawRoundedRectangle(B(1), new Pen(B(4), 1), new(8.5, y + .5, w - 17, 15), 4, 4);
                c.DrawRoundedRectangle(B(3), null, new(14, y + 6, w * .3, 3.5), 1.5, 1.5);
                c.DrawRoundedRectangle(B(i == 0 ? 5 : 9), null, new(w - 28, y + 4.5, 14, 7), 3.5, 3.5);
            }
            Brush B(int i) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(n[i])); b.Freeze(); return b; }
        }
    }
}

/// <summary>A card that opens: an icon, a title, a short line about the content, and an arrow.</summary>
public sealed class Section : Expander
{
    public static readonly DependencyProperty IconProperty = DependencyProperty.Register(nameof(Icon), typeof(string), typeof(Section));
    public static readonly DependencyProperty HintProperty = DependencyProperty.Register(nameof(Hint), typeof(string), typeof(Section));
    public string Icon { get => (string)GetValue(IconProperty); set => SetValue(IconProperty, value); }
    public string Hint { get => (string)GetValue(HintProperty); set => SetValue(HintProperty, value); }
}

public sealed class NotConverter : System.Windows.Data.IValueConverter
{
    public object Convert(object v, Type t, object p, System.Globalization.CultureInfo c) => v is false;
    public object ConvertBack(object v, Type t, object p, System.Globalization.CultureInfo c) => v is false;
}
