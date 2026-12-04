using System.Text;

namespace GlassRea.Store;

/// <summary>
/// The text that goes beside the package in an upload kit: the steps in Partner Center, the version's "What's new" and
/// the listing text from store/listing.json, each ready to paste into its box.
/// </summary>
internal static class Kit
{
    public static string Text(string version, string package, string whatsNew, IReadOnlyDictionary<string, Listing> listings)
    {
        var s = new StringBuilder();
        s.Append($"""
            Glass-Rea {version} for the Microsoft Store

            In Partner Center (https://partner.microsoft.com/dashboard), Apps and games > Glass-Rea:
            1. Start update.
            2. Packages: remove the old package, add {package} from this folder, then Save.
            3. Store listings, each language: paste "What's new" below into "What's new in this version". If
               store/listing.json changed since the last update, paste its fields below too. Then Save.
            4. Submit for certification. It usually takes up to three business days; Partner Center emails the result.

            === What's new in this version ===

            {whatsNew}

            """);
        foreach (var (language, l) in listings.OrderBy(l => l.Key, StringComparer.OrdinalIgnoreCase))
        {
            s.Append($"\n=== Store listing: {language} ===\n");
            if (l.Title != null) s.Append($"\n--- Product name ---\n{l.Title}\n");
            if (l.ShortDescription != null) s.Append($"\n--- Short description ---\n{l.ShortDescription}\n");
            if (l.Description != null) s.Append($"\n--- Description ---\n{l.Description}\n");
            if (l.Features is { Count: > 0 } f) s.Append("\n--- Product features (one per box) ---\n" + string.Join("\n", f) + "\n");
            if (l.Keywords is { Count: > 0 } k) s.Append("\n--- Search terms (one per box) ---\n" + string.Join("\n", k) + "\n");
        }
        return s.ToString().Replace("\r\n", "\n").Replace("\n", "\r\n"); // opened in Notepad on Windows
    }
}
