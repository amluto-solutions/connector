using System.Globalization;
using System.Text.Json;
namespace AmlutoConnector.Core;

/// <summary>
/// The language of the app. The English text in the code is the key, so a text without a translation shows in English.
/// The other languages are Languages/&lt;code&gt;.json, the same 37 as in Amluto Steps.
/// </summary>
public static class L
{
    public static readonly (string Code, string Name)[] All =
    [
        ("bg", "Български"), ("ca", "Català"), ("cs", "Čeština"), ("da", "Dansk"), ("de", "Deutsch"), ("et", "Eesti"), ("el", "Ελληνικά"), ("en", "English"), ("es", "Español"),
        ("fr", "Français"), ("ga", "Gaeilge"), ("hr", "Hrvatski"), ("id", "Bahasa Indonesia"), ("it", "Italiano"), ("ja", "日本語"), ("ko", "한국어"), ("lv", "Latviešu"), ("lt", "Lietuvių"),
        ("hu", "Magyar"), ("mt", "Malti"), ("nl", "Nederlands"), ("nb", "Norsk bokmål"), ("pl", "Polski"), ("pt-BR", "Português (Brasil)"), ("pt-PT", "Português (Portugal)"), ("ro", "Română"),
        ("ru", "Русский"), ("sk", "Slovenčina"), ("sl", "Slovenščina"), ("sr-Cyrl", "Српски (ћирилица)"), ("sr-Latn", "Srpski (latinica)"), ("fi", "Suomi"), ("sv", "Svenska"),
        ("vi", "Tiếng Việt"), ("tr", "Türkçe"), ("uk", "Українська"), ("zh-Hans", "简体中文"), ("zh-Hant", "繁體中文"),
    ];

    static readonly CultureInfo Region = CultureInfo.CurrentCulture;
    static Dictionary<string, string> _words = [];
    public static string Code { get; private set; } = "en";
    public static event Action? Changed;

    /// <summary>"system" is the language of Windows.</summary>
    public static void Use(string choice)
    {
        string code = All.Any(l => l.Code == choice) ? choice : Match(CultureInfo.CurrentUICulture);
        if (code == Code) return;
        _words = Read(code); Code = code;
        // Dates and numbers follow the region of the PC, unless that region has another language.
        CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = code == "en" || Match(Region) == code ? Region : CultureInfo.GetCultureInfo(code);
        Changed?.Invoke();
    }

    public static string Match(CultureInfo c)
    {
        for (; c.Name.Length > 0; c = c.Parent)
        {
            string name = c.Name switch { "pt" => "pt-PT", "no" or "nn" => "nb", "sr" => "sr-Cyrl", "zh" => "zh-Hans", var n => n };
            if (Array.Find(All, l => l.Code.Equals(name, StringComparison.OrdinalIgnoreCase)).Code is { } code) return code;
        }
        return "en";
    }

    public static Dictionary<string, string> Read(string code)
    {
        using var s = typeof(L).Assembly.GetManifestResourceStream($"Languages.{code}.json");
        return s is null ? [] : JsonSerializer.Deserialize<Dictionary<string, string>>(s) ?? [];
    }

    public static string T(string english) => _words.GetValueOrDefault(english, english);
    public static string T(string english, params object?[] values) => string.Format(CultureInfo.CurrentCulture, T(english), values);
}
