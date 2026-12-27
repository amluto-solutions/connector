using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Markup;
using AmlutoConnector.Core;
namespace AmlutoConnector.UI;

/// <summary>A text in the language of the app: {ui:T 'Settings'}. It changes at once when the user chooses another language.</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class T(string english) : MarkupExtension
{
    [ConstructorArgument("english")] public string English { get; set; } = english;
    /// <summary>A sign before the text, which has no translation.</summary>
    public string Before { get; set; } = "";
    public override object ProvideValue(IServiceProvider services) => new Binding(nameof(Now.Code)) { Source = Now.One, Converter = new Text(Before), ConverterParameter = English, Mode = BindingMode.OneWay }.ProvideValue(services);

    sealed class Text(string before) : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) => before + L.T((string)p);
        public object ConvertBack(object v, Type t, object p, CultureInfo c) => Binding.DoNothing;
    }

    public sealed class Now : INotifyPropertyChanged
    {
        public static readonly Now One = new();
        Now() => L.Changed += () => PropertyChanged?.Invoke(this, new(nameof(Code)));
        public string Code => L.Code;
        public event PropertyChangedEventHandler? PropertyChanged;
    }
}

/// <summary>A value inside a text: {Binding Name, Converter={StaticResource Say}, ConverterParameter='Open {0}'}.</summary>
public sealed class SayConverter : IValueConverter
{
    public object Convert(object v, Type t, object p, CultureInfo c) => L.T((string)p, v);
    public object ConvertBack(object v, Type t, object p, CultureInfo c) => Binding.DoNothing;
}
