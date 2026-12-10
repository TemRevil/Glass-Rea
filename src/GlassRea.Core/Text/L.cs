using System.Globalization;
using System.Text.Json;

namespace GlassRea.Core.Text;

/// <summary>
/// The words on screen in the chosen language. Every text is written in English and looked up by that English, in
/// <c>Text/zh-Hans.json</c> for Chinese; a text missing there shows in English (tests keep the table complete). The app
/// and setup pick the language at start (<see cref="Use"/>); XAML reads it through their <c>Tr</c> markup extension.
/// </summary>
public static class L
{
    public const string English = "en";
    public const string Chinese = "zh-Hans";

    private static readonly IReadOnlyDictionary<string, string> None = new Dictionary<string, string>();
    private static IReadOnlyDictionary<string, string> _words = None;

    public static string Current { get; private set; } = English;

    public static void Use(string? language)
    {
        Current = language == Chinese ? Chinese : English;
        _words = Current == Chinese ? Table(Chinese) : None;
    }

    /// <summary>
    /// The language for Windows' preferred display languages, first first: Chinese for any Chinese (Simplified is
    /// what there is, and reads better than English for Traditional readers too), English otherwise.
    /// </summary>
    public static string ForWindows(IEnumerable<string> preferred) =>
        preferred.FirstOrDefault() is { } first && first.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? Chinese : English;

    public static string T(string english) => _words.TryGetValue(english, out var words) ? words : english;

    /// <summary>A sentence with values in it: <c>F("{0} went online", name)</c>. Numbers are written with Latin digits.</summary>
    public static string F(string english, params object?[] values) => string.Format(CultureInfo.InvariantCulture, T(english), values);

    /// <summary>A short list: "a, b, c" in English, "a、b、c" in Chinese.</summary>
    public static string List(IEnumerable<string> items) => string.Join(Current == Chinese ? "、" : ", ", items);

    /// <summary>Sentences one after another: a space between them in English, none in Chinese.</summary>
    public static string Sentences(params string[] sentences) =>
        string.Join(Current == Chinese ? "" : " ", sentences.Where(s => s.Length > 0));

    /// <summary>A day of the month: "1st", "22nd" in English, "1 日" in Chinese.</summary>
    public static string Ordinal(int day) => Current == Chinese
        ? $"{day} 日"
        : day + (day % 100 is 11 or 12 or 13 ? "th" : (day % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });

    /// <summary>A date in the chosen language. <paramref name="english"/> is one of the patterns below; Chinese writes year, month, day.</summary>
    public static string Date(DateTime date, string english) => Current == Chinese
        ? date.ToString(ChineseDates.GetValueOrDefault(english, english), ChineseCulture)
        : date.ToString(english, CultureInfo.InvariantCulture);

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

    public static IReadOnlyDictionary<string, string> Table(string language)
    {
        using var stream = typeof(L).Assembly.GetManifestResourceStream($"words-{language}.json")
            ?? throw new InvalidOperationException($"No words for {language}");
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? [];
    }
}
