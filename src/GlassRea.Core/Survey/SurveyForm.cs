using System.Text.Json;
using System.Text.Json.Serialization;

namespace GlassRea.Core.Survey;

public sealed record SurveyLanguage(string Id, string Name);

public sealed record SetLimits(string[] Languages, int IdMax, int TitleMax, int MessageMax, int QuestionsMax, int OptionsMax,
    int QuestionMax, int OptionMax, int TextMax, int NotesMax);

/// <summary>
/// The survey in Settings > About > Send feedback: its languages and limits come from <c>survey/form.json</c>, which the
/// Cloudflare Worker that keeps the answers (<c>survey/src/answer.ts</c>) checks them against.
/// </summary>
public static class SurveyForm
{
    private sealed record Form(int NotesMax, int OtherLanguageMax, SurveyLanguage[] Languages, SetLimits Asks);

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private static readonly Form Definition = Load();

    public static int NotesMax => Definition.NotesMax;
    public static int OtherLanguageMax => Definition.OtherLanguageMax;
    public static IReadOnlyList<SurveyLanguage> Languages => Definition.Languages;
    /// <summary>The limits of a question set (<see cref="QuestionSet"/>), the same ones the Worker checks.</summary>
    public static SetLimits SetLimits => Definition.Asks;

    private static Form Load()
    {
        using var stream = typeof(SurveyForm).Assembly.GetManifestResourceStream("survey-form.json")
            ?? throw new InvalidOperationException("survey-form.json isn't embedded.");
        return JsonSerializer.Deserialize<Form>(stream, Web) ?? throw new InvalidOperationException("survey-form.json is empty.");
    }

    /// <summary>
    /// What's sent: the version and copy (store or setup), the two yes/no answers (null when left unanswered) and the
    /// notes. Languages are kept in the list's order and go only with "Yes", whatever was ticked before another choice.
    /// </summary>
    public static string Json(string version, bool store, bool? moreLanguages, IEnumerable<string> languages, string otherLanguage, bool? moreAsks, string notes)
    {
        var picked = moreLanguages == true ? Languages.Select(l => l.Id).Where(languages.Contains).ToArray() : [];
        var answer = new Answer(
            version,
            store ? "store" : "setup",
            moreLanguages,
            picked,
            moreLanguages == true ? Clip(otherLanguage, OtherLanguageMax) : "",
            moreAsks,
            Clip(notes, NotesMax));
        return JsonSerializer.Serialize(answer, Web);
    }

    /// <summary>Whether there's anything to send: either question answered, or notes written.</summary>
    public static bool HasAnswer(bool? moreLanguages, bool? moreAsks, string notes) =>
        moreLanguages is not null || moreAsks is not null || !string.IsNullOrWhiteSpace(notes);

    private static string Clip(string text, int max)
    {
        var s = text.Trim();
        return s.Length <= max ? s : s[..max].TrimEnd();
    }

    private sealed record Answer(
        string Version,
        string Channel,
        bool? MoreLanguages,
        string[] Languages,
        [property: JsonPropertyName("otherLanguage")] string OtherLanguage,
        bool? MoreAsks,
        string Notes);
}
