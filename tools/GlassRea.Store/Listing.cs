using System.Text.Json;
using GlassRea.Core.Updates;

namespace GlassRea.Store;

/// <summary>One language's Store listing text, as kept in store/listing.json. A field left out stays as it is in the Store.</summary>
internal sealed record Listing(string? Title, string? ShortDescription, string? Description, List<string>? Features, List<string>? Keywords);

internal static class Listings
{
    // Partner Center's own limits, so a mistake fails here in seconds instead of in certification days later.
    public const int DescriptionMax = 10_000, ShortDescriptionMax = 1_000, TitleMax = 256;
    public const int FeaturesMax = 20, FeatureMax = 200;
    public const int KeywordsMax = 7, KeywordMax = 40, KeywordWordsMax = 21;
    public const int WhatsNewMax = 1_500;

    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip };

    /// <summary>Reads the file: language (such as "en-us") to its listing. Refuses one with problems.</summary>
    public static Dictionary<string, Listing> Load(string path)
    {
        var listings = JsonSerializer.Deserialize<Dictionary<string, Listing>>(File.ReadAllText(path), Options)
            ?? throw new StoreException($"{path} is empty.");
        var problems = listings.SelectMany(l => Problems(l.Key, l.Value)).ToList();
        if (listings.Count == 0) problems.Add("it lists no language");
        if (problems.Count > 0) throw new StoreException($"{path} can't go to the Store:\n- " + string.Join("\n- ", problems));
        return new(listings, StringComparer.OrdinalIgnoreCase);
    }

    public static IEnumerable<string> Problems(string language, Listing l)
    {
        if (l.Title is { } t && (t.Trim().Length == 0 || t.Length > TitleMax)) yield return $"{language}: the title must be 1 to {TitleMax} characters.";
        if (l.Description is { } d && (d.Trim().Length == 0 || d.Length > DescriptionMax))
            yield return $"{language}: the description must be 1 to {DescriptionMax:N0} characters (it is {d.Length:N0}).";
        if (l.ShortDescription is { } s && s.Length > ShortDescriptionMax)
            yield return $"{language}: the short description is {s.Length:N0} characters, over {ShortDescriptionMax:N0}.";
        if (l.Features is { } f)
        {
            if (f.Count > FeaturesMax) yield return $"{language}: {f.Count} features, the Store takes {FeaturesMax}.";
            foreach (var x in f.Where(x => x.Trim().Length == 0 || x.Length > FeatureMax))
                yield return $"{language}: the feature \"{x}\" must be 1 to {FeatureMax} characters.";
        }
        if (l.Keywords is { } k)
        {
            if (k.Count > KeywordsMax) yield return $"{language}: {k.Count} keywords, the Store takes {KeywordsMax}.";
            foreach (var x in k.Where(x => x.Trim().Length == 0 || x.Length > KeywordMax))
                yield return $"{language}: the keyword \"{x}\" must be 1 to {KeywordMax} characters.";
            var words = k.Sum(x => x.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length);
            if (words > KeywordWordsMax) yield return $"{language}: the keywords hold {words} words, the Store takes {KeywordWordsMax}.";
        }
    }

    /// <summary>
    /// The Store's "What's new in this version": the version's section of CHANGELOG.md, as plain text the way the app's
    /// own update notes show it (bullets, no markdown).
    /// </summary>
    public static string WhatsNew(string changelog, string version)
    {
        var lines = changelog.Replace("\r", "").Split('\n');
        var start = Array.IndexOf(lines, $"## {version}");
        if (start < 0) throw new StoreException($"CHANGELOG.md has no '## {version}' section.");
        var end = Array.FindIndex(lines, start + 1, l => l.StartsWith("## ", StringComparison.Ordinal));
        if (end < 0) end = lines.Length;
        var notes = Releases.PlainNotes(string.Join("\n", lines[(start + 1)..end]));
        if (notes.Length == 0) throw new StoreException($"The '## {version}' section of CHANGELOG.md is empty.");
        if (notes.Length > WhatsNewMax)
            throw new StoreException($"The '## {version}' section of CHANGELOG.md is {notes.Length:N0} characters as plain text; the Store's \"What's new\" takes {WhatsNewMax:N0}.");
        return notes;
    }
}

/// <summary>A reason to stop that the person running the tool can act on; printed without a stack.</summary>
internal sealed class StoreException(string message) : Exception(message);
