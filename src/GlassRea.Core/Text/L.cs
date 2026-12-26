using System.Globalization;
using System.Text.Json;

namespace GlassRea.Core.Text;

/// <summary>
/// The words on screen in the chosen language. Every text is written in English and looked up by that English, in
/// <c>Text/zh-Hans.json</c> or <c>Text/fr.json</c>; a text missing there shows in English (tests keep the tables
/// complete). The app and setup pick the language at start (<see cref="Use"/>); XAML reads it through their <c>Tr</c> markup extension.
/// </summary>
public static class L
{
    public const string English = "en";
    public const string Chinese = "zh-Hans";
    public const string French = "fr";

    /// <summary>Every language, each named in its own words, so anyone can find theirs in Settings.</summary>
    public static readonly IReadOnlyList<(string Id, string Name)> Languages = ((string, string)[])[(English, "English"), (French, "Français"), (Chinese, "中文")];

    private static readonly IReadOnlyDictionary<string, string> None = new Dictionary<string, string>();
    private static IReadOnlyDictionary<string, string> _words = None;

    public static string Current { get; private set; } = English;

    public static void Use(string? language)
    {
        Current = language is Chinese or French ? language : English;
        _words = Current == English ? None : Table(Current);
    }

    /// <summary>
    /// The language for Windows' display language (such as "zh-TW"): Chinese for any Chinese (Simplified is what there
    /// is, and reads better than English for Traditional readers too), French for any French, English otherwise.
    /// </summary>
    public static string ForWindows(string? windows) =>
        windows is null ? English
        : windows.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? Chinese
        : windows.Equals("fr", StringComparison.OrdinalIgnoreCase) || windows.StartsWith("fr-", StringComparison.OrdinalIgnoreCase) ? French
        : English;

    public static string T(string english) => _words.TryGetValue(english, out var words) ? words : english;

    /// <summary>A sentence with values in it: <c>F("{0} went online", name)</c>. Numbers are written with Latin digits.</summary>
    public static string F(string english, params object?[] values) => string.Format(CultureInfo.InvariantCulture, T(english), values);

    /// <summary>A short list: "a, b, c" in English and French, "a、b、c" in Chinese.</summary>
    public static string List(IEnumerable<string> items) => string.Join(Current == Chinese ? "、" : ", ", items);

    /// <summary>Sentences one after another: a space between them in English and French, none in Chinese.</summary>
    public static string Sentences(params string[] sentences) =>
        string.Join(Current == Chinese ? "" : " ", sentences.Where(s => s.Length > 0));

    /// <summary>A day of the month: "1st", "22nd" in English, "1er", "22" in French, "1 日" in Chinese.</summary>
    public static string Ordinal(int day) => Current == Chinese ? $"{day} 日"
        : Current == French ? (day == 1 ? "1er" : $"{day}")
        : day + (day % 100 is 11 or 12 or 13 ? "th" : (day % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });

    /// <summary>
    /// A date in the chosen language. <paramref name="english"/> is one of the patterns below; Chinese writes year,
    /// month, day; French keeps the order, with "1er" for the first and no comma after the day's name.
    /// </summary>
    public static string Date(DateTime date, string english) => Current switch
    {
        Chinese => date.ToString(ChineseDates.GetValueOrDefault(english, english), ChineseCulture),
        French => date.ToString(FrenchDate(english, date.Day), FrenchCulture),
        _ => date.ToString(english, CultureInfo.InvariantCulture),
    };

    private static string FrenchDate(string english, int day)
    {
        var pattern = english.Replace("dddd, ", "dddd ", StringComparison.Ordinal);
        return day == 1 ? pattern.Replace("d MMM", "'1er' MMM", StringComparison.Ordinal) : pattern;
    }

    public static string Date(DateTimeOffset date, string english) => Date(date.DateTime, english);

    private static readonly Dictionary<string, string> ChineseDates = new()
    {
        ["d MMM yyyy"] = "yyyy年M月d日",
        ["d MMM yyyy, HH:mm"] = "yyyy年M月d日 HH:mm",
        ["dddd d MMMM"] = "M月d日 dddd",
        ["dddd d MMM"] = "M月d日 dddd",
        ["dddd, d MMM yyyy"] = "yyyy年M月d日 dddd",
        ["d MMM"] = "M月d日",
        ["MMMM yyyy"] = "yyyy年M月",
        ["ddd"] = "ddd",
    };

    /// <summary>Day and month names in Chinese; its digits are Latin, as every number here is.</summary>
    private static readonly CultureInfo ChineseCulture = CultureInfo.GetCultureInfo("zh-CN");

    /// <summary>Day and month names in French; the time keeps its colon and every digit is Latin.</summary>
    private static readonly CultureInfo FrenchCulture = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>
    /// A text that stands alone, such as a page's period: French writes its days and months in lower case, so the first
    /// letter is raised.
    /// </summary>
    public static string Capital(string text) =>
        Current == French && text.Length > 0 ? char.ToUpperInvariant(text[0]) + text[1..] : text;

    /// <summary>A number in Latin digits: "2.5" in English and Chinese, "2,5" in French.</summary>
    public static string Number(double value, string format = "0.##")
    {
        var text = value.ToString(format, CultureInfo.InvariantCulture);
        return Current == French ? text.Replace('.', ',') : text;
    }

    /// <summary>"87%", or "87 %" (a space that never breaks) in French.</summary>
    public static string Percent(int value) => value.ToString(CultureInfo.InvariantCulture) + (Current == French ? "\u00A0%" : "%");

    /// <summary>Sizes from a byte up. French counts in octets.</summary>
    public static IReadOnlyList<string> SizeUnits => Current == French ? (string[])["o", "Ko", "Mo", "Go", "To"] : (string[])["B", "KB", "MB", "GB", "TB"];

    public static IReadOnlyDictionary<string, string> Table(string language)
    {
        using var stream = typeof(L).Assembly.GetManifestResourceStream($"words-{language}.json")
            ?? throw new InvalidOperationException($"No words for {language}");
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? [];
    }
}
