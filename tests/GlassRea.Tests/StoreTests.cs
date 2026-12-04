using GlassRea.Store;

namespace GlassRea.Tests;

public class StoreTests
{
    private static Dictionary<string, Listing> Text(List<string>? keywords = null) => new(StringComparer.OrdinalIgnoreCase)
    {
        ["en-us"] = new("Glass-Rea: Data Usage Monitor", "New short", "New description", ["Data per app", "Blocking"], keywords ?? ["data usage"]),
    };

    [Fact]
    public void TheKitHasTheStepsWhatsNewAndEveryListingFieldReadyToPaste()
    {
        var text = Kit.Text("1.2.11", "Glass-Rea_1.2.11.0_x64.msix", "• Faster\n• Smaller", Text());
        Assert.Contains("Glass-Rea 1.2.11 for the Microsoft Store", text);
        Assert.Contains("add Glass-Rea_1.2.11.0_x64.msix from this folder", text);
        Assert.Contains("=== What's new in this version ===\r\n\r\n• Faster\r\n• Smaller\r\n", text);
        Assert.Contains("=== Store listing: en-us ===", text);
        Assert.Contains("--- Product name ---\r\nGlass-Rea: Data Usage Monitor\r\n", text);
        Assert.Contains("--- Short description ---\r\nNew short\r\n", text);
        Assert.Contains("--- Description ---\r\nNew description\r\n", text);
        Assert.Contains("--- Product features (one per box) ---\r\nData per app\r\nBlocking\r\n", text);
        Assert.Contains("--- Search terms (one per box) ---\r\ndata usage\r\n", text);
        Assert.DoesNotMatch("(?<!\r)\n", text); // Notepad line ends throughout
    }

    [Fact]
    public void AFieldLeftOutOfTheFileIsLeftOutOfTheKit()
    {
        var text = Kit.Text("1.2.11", "p.msix", "• x", new Dictionary<string, Listing> { ["en-us"] = new(null, null, "Only this", null, null) });
        Assert.Contains("--- Description ---\r\nOnly this", text);
        Assert.DoesNotContain("--- Product name ---", text);
        Assert.DoesNotContain("--- Search terms", text);
    }

    [Fact]
    public void ListingLimitsAreThePartnerCenterOnes()
    {
        Assert.Empty(Listings.Problems("en-us", Text()["en-us"]));
        Assert.NotEmpty(Listings.Problems("en-us", Text(keywords: [.. Enumerable.Range(1, 8).Select(i => $"k{i}")])["en-us"]));
        Assert.NotEmpty(Listings.Problems("en-us", Text(keywords: [new string('k', 41)])["en-us"]));
        Assert.NotEmpty(Listings.Problems("en-us", Text(keywords: ["a b c d e f g h", "a b c d e f g h", "a b c d e f"])["en-us"])); // 22 words
        Assert.Empty(Listings.Problems("en-us", Text(keywords: ["a b c d e f g h", "a b c d e f g h", "a b c d e"])["en-us"]));    // 21
        Assert.NotEmpty(Listings.Problems("en-us", new(null, null, new string('d', 10_001), null, null)));
        Assert.NotEmpty(Listings.Problems("en-us", new(null, null, null, [.. Enumerable.Range(1, 21).Select(i => $"f{i}")], null)));
        Assert.NotEmpty(Listings.Problems("en-us", new(null, null, null, [new string('f', 201)], null)));
    }

    [Fact]
    public void WhatsNewIsTheVersionsChangelogSectionAsPlainText()
    {
        const string changelog = "# Changelog\r\n\r\n## Unreleased\r\n\r\n- Later\r\n\r\n## 1.2.9\r\n\r\n- The **service** answers.\r\n- `docs/service-security.md` says how.\r\n\r\n## 1.2.8\r\n\r\n- Older\r\n";
        Assert.Equal("• The service answers.\n• docs/service-security.md says how.", Listings.WhatsNew(changelog, "1.2.9"));
        Assert.Throws<StoreException>(() => Listings.WhatsNew(changelog, "1.2.12"));
        Assert.Throws<StoreException>(() => Listings.WhatsNew("## 1.3\n\n- " + new string('x', 1_500), "1.3"));
    }

    [Fact]
    public void TheRepositorysListingAndNotesFitTheStore()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "GlassRea.slnx"))) root = Path.GetDirectoryName(root)!;
        var listings = Listings.Load(Path.Combine(root, "store", "listing.json"));
        Assert.True(listings.ContainsKey("en-us"));
        var version = System.Xml.Linq.XDocument.Load(Path.Combine(root, "Directory.Build.props")).Descendants("Version").First().Value;
        Assert.NotEmpty(Listings.WhatsNew(File.ReadAllText(Path.Combine(root, "CHANGELOG.md")), version));
    }
}
