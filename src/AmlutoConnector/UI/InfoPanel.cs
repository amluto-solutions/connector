using AmlutoConnector.Core;
using System.Windows;
using System.Windows.Controls;


namespace AmlutoConnector.UI;

/// <summary>The rows of the connection info with a copy button. The large and the small window share it.</summary>
public sealed class InfoPanel : StackPanel
{
    readonly Grid _rows = new();
    ProfileVm? _vm;

    public InfoPanel()
    {
        _rows.ColumnDefinitions.Add(new() { Width = new(130) }); _rows.ColumnDefinitions.Add(new());
        var copy = new Button { Content = L.T("Copy"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 8, 0, 6), Padding = new(12, 6, 12, 6) };
        System.Windows.Automation.AutomationProperties.SetName(copy, L.T("Copy connection info"));
        copy.Click += async (_, _) =>
        {
            try { Clipboard.SetText(string.Join("\r\n", (_vm?.Info ?? []).Select(r => $"{r.Label}: {r.Value.Replace("\n", ", ")}"))); copy.Content = L.T("Copied"); }
            catch (System.Runtime.InteropServices.ExternalException) { copy.Content = L.T("Not copied. Try again"); }
            await Task.Delay(1800); copy.Content = L.T("Copy");
        };
        Children.Add(_rows); Children.Add(copy);
        DataContextChanged += (_, _) => { if (_vm is not null) _vm.PropertyChanged -= Changed; _vm = DataContext as ProfileVm; if (_vm is not null) _vm.PropertyChanged += Changed; Draw(); };
    }

    void Changed(object? s, System.ComponentModel.PropertyChangedEventArgs e) { if (e.PropertyName == nameof(ProfileVm.Info)) Draw(); }

    void Draw()
    {
        _rows.Children.Clear(); _rows.RowDefinitions.Clear();
        foreach (var r in _vm?.Info ?? [])
        {
            int row = _rows.RowDefinitions.Count; _rows.RowDefinitions.Add(new() { Height = GridLength.Auto });
            var label = new TextBlock { Text = r.Label, Style = (Style)FindResource("Sub"), Margin = new(0, 3, 8, 3) }; var value = new TextBlock { Text = r.Value, FontSize = 13, Margin = new(0, 3, 0, 3) };
            Grid.SetRow(label, row); Grid.SetRow(value, row); Grid.SetColumn(value, 1); _rows.Children.Add(label); _rows.Children.Add(value);
        }
    }
}
