using System.Text.Json;
using System.Text.RegularExpressions;
using GlassRea.Core.Text;

namespace GlassRea.Core.Survey;

public enum QuestionType { Choice, Choices, Text, Notes }

/// <summary>A text in each of the set's languages; shown in the app's (<see cref="L.Current"/>).</summary>
public sealed record Words(IReadOnlyDictionary<string, string> ByLanguage)
{
    public override string ToString() => ByLanguage.TryGetValue(L.Current, out var s) ? s : ByLanguage[L.English];
}

public sealed record SetOption(string Id, Words Text);

public sealed record SetQuestion(string Id, QuestionType Type, Words Text, IReadOnlyList<SetOption> Options);

/// <summary>
/// Questions offered without an update: written and published on the survey Worker (<c>survey/src/ask.ts</c>), read by
/// the app once a day (<c>App/Support/QuestionSets.cs</c>). <see cref="Parse"/> checks a set as the Worker does, with
/// the same limits from <c>survey/form.json</c>, so the app shows only plain text of known shapes, whatever arrives.
/// </summary>
public sealed partial record QuestionSet(string Id, Words Title, Words Message, IReadOnlyList<SetQuestion> Questions)
{
    private static SetLimits Limits => SurveyForm.SetLimits;

    [GeneratedRegex("^[a-z0-9][a-z0-9-]*$")]
    private static partial Regex IdPattern();

    /// <summary>The set, or null when it isn't one this version can show safely.</summary>
    public static QuestionSet? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var questions = root.GetProperty("questions");
            if (questions.ValueKind != JsonValueKind.Array || questions.GetArrayLength() is 0 || questions.GetArrayLength() > Limits.QuestionsMax) return null;
            var list = new List<SetQuestion>();
            foreach (var q in questions.EnumerateArray())
            {
                var type = q.GetProperty("type").GetString() switch
                {
                    "choice" => QuestionType.Choice,
                    "choices" => QuestionType.Choices,
                    "text" => QuestionType.Text,
                    "notes" => QuestionType.Notes,
                    _ => throw new FormatException("type"),
                };
                var options = new List<SetOption>();
                if (type is QuestionType.Choice or QuestionType.Choices)
                {
                    var raw = q.GetProperty("options");
                    if (raw.GetArrayLength() < 2 || raw.GetArrayLength() > Limits.OptionsMax) return null;
                    foreach (var o in raw.EnumerateArray()) options.Add(new SetOption(IdOf(o), Text(o.GetProperty("text"), Limits.OptionMax)));
                    if (options.Select(o => o.Id).Distinct().Count() != options.Count) return null;
                }
                else if (q.TryGetProperty("options", out _)) return null;
                list.Add(new SetQuestion(IdOf(q), type, Text(q.GetProperty("text"), Limits.QuestionMax), options));
            }
            if (list.Select(q => q.Id).Distinct().Count() != list.Count) return null;
            return new QuestionSet(IdOf(root), Text(root.GetProperty("title"), Limits.TitleMax), Text(root.GetProperty("message"), Limits.MessageMax), list);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    private static string IdOf(JsonElement e)
    {
        var id = e.GetProperty("id").GetString() ?? "";
        return IdPattern().IsMatch(id) && id.Length <= Limits.IdMax ? id : throw new FormatException("id");
    }

    /// <summary>One plain line in every language the app shows, within <paramref name="max"/>.</summary>
    private static Words Text(JsonElement e, int max)
    {
        var words = new Dictionary<string, string>();
        foreach (var language in Limits.Languages)
        {
            var s = e.GetProperty(language).GetString()?.Trim() ?? "";
            if (s.Length == 0 || s.Length > max || s.Any(c => char.IsControl(c) || c is '<' or '>')) throw new FormatException("text");
            words[language] = s;
        }
        return new Words(words);
    }

    /// <summary>
    /// What's sent: the set, the version and copy, the language it was read in, and only what was answered (an option
    /// id for a choice, a list in the set's order for choices, trimmed text within its limit).
    /// </summary>
    public string AnswerJson(string version, bool store, IReadOnlyDictionary<string, object> responses)
    {
        var kept = new Dictionary<string, object>();
        foreach (var q in Questions)
        {
            if (!responses.TryGetValue(q.Id, out var value)) continue;
            switch (q.Type)
            {
                case QuestionType.Choice when value is string id && q.Options.Any(o => o.Id == id):
                    kept[q.Id] = id;
                    break;
                case QuestionType.Choices when value is IEnumerable<string> ids:
                    var picked = q.Options.Select(o => o.Id).Where(ids.Contains).ToArray();
                    if (picked.Length > 0) kept[q.Id] = picked;
                    break;
                case QuestionType.Text or QuestionType.Notes when value is string text && text.Trim() is { Length: > 0 } s:
                    var max = q.Type == QuestionType.Text ? Limits.TextMax : Limits.NotesMax;
                    kept[q.Id] = s.Length <= max ? s : s[..max].TrimEnd();
                    break;
            }
        }
        return JsonSerializer.Serialize(new
        {
            askId = Id,
            version,
            channel = store ? "store" : "setup",
            language = Limits.Languages.Contains(L.Current) ? L.Current : L.English,
            responses = kept,
        });
    }

    public static bool HasAnswer(IReadOnlyDictionary<string, object> responses) => responses.Values.Any(v => v switch
    {
        string s => !string.IsNullOrWhiteSpace(s),
        IEnumerable<string> list => list.Any(),
        _ => false,
    });
}
