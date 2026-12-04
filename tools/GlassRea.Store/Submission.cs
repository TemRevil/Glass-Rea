using System.Text.Json.Nodes;

namespace GlassRea.Store;

/// <summary>
/// Changes a new submission (the Store's copy of the last published one) into the update: the listing text, "What's
/// new" and the package. Everything else in it, such as pricing, notes for certification and screenshots, is left as
/// it was copied, so what was set in Partner Center carries over.
/// </summary>
internal static class Submission
{
    public static void Apply(JsonObject submission, IReadOnlyDictionary<string, Listing> listings, string whatsNew, string packageFile, Version packageVersion)
    {
        var languages = Child<JsonObject>(submission, "listings") ?? throw new StoreException("The Store's submission has no listings.");
        // Every language the Store shows must get this version's "What's new", or it would keep the last version's.
        var missing = languages.Select(l => l.Key).Where(l => !listings.ContainsKey(l)).ToList();
        if (missing.Count > 0) throw new StoreException($"The Store lists the app in {string.Join(", ", missing)}, which store/listing.json doesn't have.");
        foreach (var (language, listing) in listings)
        {
            // A new language needs screenshots and more in Partner Center first.
            var entry = Child<JsonObject>(languages, language)
                ?? throw new StoreException($"store/listing.json has {language}, which the Store listing doesn't. Add the language in Partner Center first.");
            var b = Child<JsonObject>(entry, "baseListing") ?? throw new StoreException($"The Store's {language} listing has no baseListing.");
            if (listing.Title is { } t) Set(b, "title", t);
            if (listing.ShortDescription is { } s) Set(b, "shortDescription", s);
            if (listing.Description is { } d) Set(b, "description", d);
            if (listing.Features is { } f) Set(b, "features", new JsonArray([.. f.Select(x => (JsonNode)x)]));
            if (listing.Keywords is { } k) Set(b, "keywords", new JsonArray([.. k.Select(x => (JsonNode)x)]));
            Set(b, "releaseNotes", whatsNew);
        }

        var packages = Child<JsonArray>(submission, "applicationPackages") ?? throw new StoreException("The Store's submission has no package list.");
        foreach (var p in packages.OfType<JsonObject>().ToList())
        {
            // The copy holds the packages already in the Store. One at this version or later means it was sent before.
            if (Str(p, "version") is { } v && Version.TryParse(v, out var had) && had >= packageVersion)
                throw new StoreException($"The Store already has {had}. Raise <Version> in Directory.Build.props for the next update.");
            if (Str(p, "fileStatus") == "PendingUpload") packages.Remove(p);
            else Set(p, "fileStatus", "PendingDelete"); // replaced by the new one, as Partner Center does
        }
        packages.Add(new JsonObject { ["fileName"] = packageFile, ["fileStatus"] = "PendingUpload" });
    }

    /// <summary>
    /// Whether a submission in progress is the draft this tool prepared for this package (its file waiting to be taken
    /// in), which a run without --draft then sends. Anything else in progress was made some other way and is left alone.
    /// </summary>
    public static bool IsDraftOf(JsonObject submission, string packageFile) =>
        Child<JsonArray>(submission, "applicationPackages")?.OfType<JsonObject>().Any(p =>
            string.Equals(Str(p, "fileName"), packageFile, StringComparison.OrdinalIgnoreCase) && Str(p, "fileStatus") == "PendingUpload") == true;

    /// <summary>Finds a property whatever its casing (the REST API answers camelCase, other tools write PascalCase).</summary>
    public static T? Child<T>(JsonObject o, string name) where T : JsonNode =>
        o.FirstOrDefault(p => string.Equals(p.Key, name, StringComparison.OrdinalIgnoreCase)).Value as T;

    public static string? Str(JsonObject o, string name) =>
        o.FirstOrDefault(p => string.Equals(p.Key, name, StringComparison.OrdinalIgnoreCase)).Value is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    /// <summary>Sets a property under the casing it already has.</summary>
    private static void Set(JsonObject o, string name, JsonNode? value)
    {
        var key = o.FirstOrDefault(p => string.Equals(p.Key, name, StringComparison.OrdinalIgnoreCase)).Key ?? name;
        o[key] = value;
    }
}
