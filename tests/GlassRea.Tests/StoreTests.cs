using System.Text.Json.Nodes;
using GlassRea.Store;

namespace GlassRea.Tests;

public class StoreTests
{
    // The shape the Store's API returns for a new submission (a copy of the last published one), cut down.
    private static JsonObject Copy(string packageVersion = "1.2.10.0", string pricingKey = "pricing", string extraLanguage = "") => (JsonObject)JsonNode.Parse($$"""
        {
          "id": "1152921505690000000",
          "{{pricingKey}}": { "trialPeriod": "NoFreeTrial", "priceId": "Free" },
          "notesForCertification": "Fixed in 1.2.10; checked as administrator and standard user.",
          "listings": {
            "en-us": {
              "baseListing": {
                "copyrightAndTrademarkInfo": "Tem Revil",
                "keywords": [ "old" ],
                "description": "Old description",
                "features": [ "Old feature" ],
                "releaseNotes": "First Microsoft Store release.",
                "images": [ { "fileName": "shot1.png", "fileStatus": "Uploaded", "imageType": "Screenshot" } ],
                "title": "Glass-Rea: Data Usage Monitor",
                "shortDescription": "Old short"
              },
              "platformOverrides": {}
            }{{extraLanguage}}
          },
          "fileUploadUrl": "https://blob/upload?sv=2017&sig=x",
          "applicationPackages": [
            { "fileName": "Glass-Rea_{{packageVersion}}_x64.msix", "fileStatus": "Uploaded", "id": "1", "version": "{{packageVersion}}", "architecture": "x64" }
          ]
        }
        """)!;

    private static Dictionary<string, Listing> Text(List<string>? keywords = null) => new(StringComparer.OrdinalIgnoreCase)
    {
        ["en-us"] = new("Glass-Rea: Data Usage Monitor", "New short", "New description", ["Data per app", "Blocking"], keywords ?? ["data usage"]),
    };

    [Fact]
    public void AnUpdateCarriesTheTextAndPackageAndKeepsTheRest()
    {
        var s = Copy();
        Submission.Apply(s, Text(), "• Faster", "Glass-Rea_1.2.11.0_x64.msix", new Version(1, 2, 11, 0));

        var b = s["listings"]!["en-us"]!["baseListing"]!;
        Assert.Equal("New description", (string?)b["description"]);
        Assert.Equal("New short", (string?)b["shortDescription"]);
        Assert.Equal("• Faster", (string?)b["releaseNotes"]);
        Assert.Equal(["Data per app", "Blocking"], b["features"]!.AsArray().Select(x => (string?)x));
        Assert.Equal(["data usage"], b["keywords"]!.AsArray().Select(x => (string?)x));
        // What only Partner Center sets stays as it was.
        Assert.Equal("Tem Revil", (string?)b["copyrightAndTrademarkInfo"]);
        Assert.Equal("shot1.png", (string?)b["images"]![0]!["fileName"]);
        Assert.Equal("Fixed in 1.2.10; checked as administrator and standard user.", (string?)s["notesForCertification"]);
        Assert.Equal("Free", (string?)s["pricing"]!["priceId"]);

        var packages = s["applicationPackages"]!.AsArray();
        Assert.Equal(2, packages.Count);
        Assert.Equal("PendingDelete", (string?)packages[0]!["fileStatus"]);
        Assert.Equal("Glass-Rea_1.2.11.0_x64.msix", (string?)packages[1]!["fileName"]);
        Assert.Equal("PendingUpload", (string?)packages[1]!["fileStatus"]);
    }

    [Fact]
    public void AFieldLeftOutOfTheFileStaysAsItIs()
    {
        var s = Copy();
        var text = new Dictionary<string, Listing>(StringComparer.OrdinalIgnoreCase) { ["EN-US"] = new(null, null, null, null, null) };
        Submission.Apply(s, text, "• Faster", "p.msix", new Version(1, 2, 11, 0));
        var b = s["listings"]!["en-us"]!["baseListing"]!;
        Assert.Equal("Old description", (string?)b["description"]);
        Assert.Equal(["old"], b["keywords"]!.AsArray().Select(x => (string?)x));
        Assert.Equal("• Faster", (string?)b["releaseNotes"]); // always this version's
    }

    [Fact]
    public void KeepsTheCasingTheStoreUsed()
    {
        var s = (JsonObject)JsonNode.Parse(Copy().ToJsonString().Replace("\"description\"", "\"Description\""))!;
        Submission.Apply(s, Text(), "• Faster", "p.msix", new Version(1, 2, 11, 0));
        var b = s["listings"]!["en-us"]!["baseListing"]!.AsObject();
        Assert.Equal("New description", (string?)b["Description"]);
        Assert.False(b.ContainsKey("description"));
    }

    [Theory]
    [InlineData("1.2.11.0")]
    [InlineData("1.3.0.0")]
    public void RefusesAVersionTheStoreAlreadyHas(string inStore)
    {
        var e = Assert.Throws<StoreException>(() => Submission.Apply(Copy(inStore), Text(), "• x", "p.msix", new Version(1, 2, 11, 0)));
        Assert.Contains("Raise <Version>", e.Message);
    }

    [Fact]
    public void RefusesToLeaveALanguageWithLastVersionsNotes()
    {
        var s = Copy(extraLanguage: """, "ar-sa": { "baseListing": { "description": "x" } }""");
        var e = Assert.Throws<StoreException>(() => Submission.Apply(s, Text(), "• x", "p.msix", new Version(1, 2, 11, 0)));
        Assert.Contains("ar-sa", e.Message);
    }

    [Fact]
    public void RefusesALanguageTheStoreListingLacks()
    {
        var text = Text();
        text["fr-fr"] = new(null, null, "Bonjour", null, null);
        var e = Assert.Throws<StoreException>(() => Submission.Apply(Copy(), text, "• x", "p.msix", new Version(1, 2, 11, 0)));
        Assert.Contains("fr-fr", e.Message);
    }

    [Fact]
    public void OnlyItsOwnDraftForThisPackageIsSentLater()
    {
        var draft = Copy();
        Submission.Apply(draft, Text(), "• x", "Glass-Rea_1.2.11.0_x64.msix", new Version(1, 2, 11, 0));
        Assert.True(Submission.IsDraftOf(draft, "Glass-Rea_1.2.11.0_x64.msix"));
        Assert.False(Submission.IsDraftOf(draft, "Glass-Rea_1.2.12.0_x64.msix")); // a draft for another version
        Assert.False(Submission.IsDraftOf(Copy(), "Glass-Rea_1.2.10.0_x64.msix")); // the package already taken in
        Assert.False(Submission.IsDraftOf(Copy(), "Glass-Rea_1.2.11.0_x64.msix")); // made by hand, no package waiting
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
