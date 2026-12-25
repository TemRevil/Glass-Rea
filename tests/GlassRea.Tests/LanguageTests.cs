using System.Net;
using System.Text.RegularExpressions;
using GlassRea.Core.Alerts;
using GlassRea.Core.Protocol;
using GlassRea.Core.Text;
using GlassRea.Core.Usage;

namespace GlassRea.Tests;

/// <summary>Tests that switch <see cref="L"/>'s language run alone, so no other test sees another language.</summary>
[CollectionDefinition("Language", DisableParallelization = true)]
public sealed class LanguageCollection;

[Collection("Language")]
public sealed partial class LanguageTests : IDisposable
{
    public void Dispose() => L.Use(L.English);

    /// <summary>Every language but English, each with a table that must be complete.</summary>
    public static TheoryData<string> Translated => new(L.Languages.Select(l => l.Id).Where(id => id != L.English));

    private static string Root()
    {
        var dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, "GlassRea.slnx"))) dir = Path.GetDirectoryName(dir)!;
        return dir;
    }

    private static IEnumerable<string> Sources(string pattern) =>
        new[] { "GlassRea.App", "GlassRea.Setup", "GlassRea.Core" }
            .SelectMany(p => Directory.EnumerateFiles(Path.Combine(Root(), "src", p), pattern, SearchOption.AllDirectories))
            .Where(f => !Regex.IsMatch(f, @"[\\/](obj|bin)[\\/]"));

    /// <summary>Texts made at run time, so they appear in no <c>L.T</c> call of their own.</summary>
    private static IEnumerable<string> BuiltAtRunTime()
    {
        string[] kinds = [DeviceKinds.Router, DeviceKinds.Computer, DeviceKinds.Phone, DeviceKinds.Tablet, DeviceKinds.Tv, DeviceKinds.Speaker,
            DeviceKinds.Printer, DeviceKinds.Console, DeviceKinds.Camera, DeviceKinds.Watch, DeviceKinds.SmartHome, DeviceKinds.Storage, DeviceKinds.Network];
        foreach (var k in kinds) { var w = DeviceKinds.Words(k)!.Value; yield return w.Alone; yield return w.After; }
        foreach (var d in Cycle.WeekStarts) yield return d.ToString();
        string[] more =
        [
            "{0} device", "Windows PC", "Private device", "Unnamed device",
            // The history import's states (Service/History/SrumImporter.cs).
            "pending", "Importing Windows history...", "Imported: Windows had no earlier history",
            // The service's refusals a person can meet (Service/PipeServer.cs, FirewallManager.cs).
            "Unknown app.", "This svchost process hosts several services; blocking it would cut them all off.",
            "That device isn't in the list any more.", "That network isn't in the list any more.", "Which device?", "Which network?",
            "Limits must be a whole number of bytes.", "The monthly reset day must be a whole number from 1 to 31.",
            GlassRea.Service.PipeServer.Refusal,
            // The accent colours (App/Support/Appearance.cs).
            "Blue", "Iris", "Jade", "Sapphire", "Rose", "Saffron", "Copper",
        ];
        foreach (var m in more) yield return m;
        // The survey Worker's refusals, shown as it sends them (survey/src/answer.ts, survey/src/index.ts).
        yield return "These questions are closed now. Thank you all the same.";
        foreach (Match m in Regex.Matches(File.ReadAllText(Path.Combine(Root(), "survey", "src", "answer.ts")), "return \"([^\"]+)\";"))
            yield return m.Groups[1].Value;
    }

    /// <summary>Every English text the app and setup look up: XAML's <c>{l:Tr}</c> and the literals inside C#'s <c>L.T</c> and <c>L.F</c>.</summary>
    private static HashSet<string> Used()
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in Sources("*.xaml"))
        {
            var xaml = File.ReadAllText(file);
            foreach (Match m in Regex.Matches(xaml, @"\{l:Tr Text='([^']*)'\}")) used.Add(WebUtility.HtmlDecode(m.Groups[1].Value));
            foreach (Match m in Regex.Matches(xaml, @"\{l:Tr Text=&quot;(.*?)&quot;\}")) used.Add(WebUtility.HtmlDecode(m.Groups[1].Value));
        }
        foreach (var file in Sources("*.cs"))
        {
            var code = Regex.Replace(File.ReadAllText(file), @"^\s*///.*$", "", RegexOptions.Multiline);
            foreach (Match call in CallPattern().Matches(code))
            {
                var open = call.Index + call.Length - 1;
                var (end, comma) = Arguments(code, open);
                var stop = call.Groups[1].Value == "F" && comma > 0 ? comma : end;
                foreach (var (text, interpolated) in Literals(code[open..stop]))
                {
                    Assert.False(interpolated, $"An interpolated string inside L.{call.Groups[1].Value} in {file}: {text}");
                    used.Add(Regex.Unescape(text));
                }
            }
        }
        return used;
    }

    [GeneratedRegex(@"\bL\.(T|F)\(")]
    private static partial Regex CallPattern();

    /// <summary>Where the parentheses opened at <paramref name="open"/> close, and their first top-level comma (0 if none).</summary>
    private static (int End, int Comma) Arguments(string code, int open)
    {
        var depth = 0;
        var comma = 0;
        for (var i = open; i < code.Length; i++)
        {
            var c = code[i];
            if (c == '"') { i = EndOfString(code, i); continue; }
            if (c == '\'') { i = code.IndexOf('\'', i + (code[i + 1] == '\\' ? 3 : 2)); continue; }
            if (c is '(' or '[' or '{') depth++;
            else if (c is ')' or ']' or '}' && --depth == 0) return (i, comma);
            else if (c == ',' && depth == 1 && comma == 0) comma = i;
        }
        throw new InvalidOperationException("Unclosed call");
    }

    private static int EndOfString(string code, int quote)
    {
        var verbatim = quote > 0 && code[quote - 1] == '@';
        for (var i = quote + 1; i < code.Length; i++)
        {
            if (!verbatim && code[i] == '\\') { i++; continue; }
            if (code[i] == '"') return i;
        }
        throw new InvalidOperationException("Unclosed string");
    }

    private static IEnumerable<(string Text, bool Interpolated)> Literals(string code)
    {
        for (var i = 0; i < code.Length; i++)
        {
            if (code[i] == '\'') { i = code.IndexOf('\'', i + (code[i + 1] == '\\' ? 3 : 2)); continue; }
            if (code[i] != '"') continue;
            var end = EndOfString(code, i);
            yield return (code[(i + 1)..end], i > 0 && code[i - 1] == '$');
            i = end;
        }
    }

    [Theory, MemberData(nameof(Translated))]
    public void EveryTextIsTranslated(string language)
    {
        var table = L.Table(language);
        var missing = Used().Concat(BuiltAtRunTime()).Distinct().Where(t => !table.ContainsKey(t)).ToList();
        Assert.True(missing.Count == 0, $"No {language} for:\n" + string.Join("\n", missing));
    }

    [Theory, MemberData(nameof(Translated))]
    public void TheTableHoldsNothingUnused(string language)
    {
        var used = Used().Concat(BuiltAtRunTime()).ToHashSet();
        var unused = L.Table(language).Keys.Where(k => !used.Contains(k)).ToList();
        Assert.True(unused.Count == 0, "Unused:\n" + string.Join("\n", unused));
    }

    [Theory, MemberData(nameof(Translated))]
    public void EachTranslationKeepsItsValues(string language)
    {
        foreach (var (english, words) in L.Table(language))
        {
            static string Holes(string s) => string.Join(",", Regex.Matches(s, @"\{\d\}").Select(m => m.Value).Distinct().Order());
            Assert.True(Holes(english) == Holes(words), $"{english} => {words}");
        }
    }

    [Theory, MemberData(nameof(Translated))]
    public void EachTranslationFollowsTheTextRules(string language)
    {
        foreach (var (english, words) in L.Table(language))
        {
            Assert.DoesNotContain("\u2014", words); // em dash, and so the Chinese "——"
            Assert.DoesNotMatch("[\u0660-\u0669\u06F0-\u06F9\uFF10-\uFF19]", words); // Latin digits only
            Assert.False(string.IsNullOrWhiteSpace(words), english);
        }
    }

    [Fact]
    public void FrenchPunctuationNeverStartsALine()
    {
        // French puts a space before : ; ? ! % and inside « », which must not break.
        foreach (var (english, words) in L.Table(L.French))
        {
            Assert.DoesNotMatch("(?<!\u00A0)([:;?!](?=\\s|$)|[%»])|«(?!\u00A0)|\"", words);
            Assert.Equal(english.StartsWith(' '), words.StartsWith(' ')); // glued after another text, like " on {0}"
        }
    }

    [Fact]
    public void NoScreenTextInXamlIsLeftInEnglish()
    {
        string[] attributes = ["Text", "Content", "Header", "PlaceholderText", "Title", "Message", "ToolTipService.ToolTip", "OnContent", "OffContent",
            "Description", "AutomationProperties.Name", "Label", "CloseButtonText", "PrimaryButtonText", "SecondaryButtonText"];
        string[] same = ["Glass-Rea", ".NET 10", "temrevil.com"]; // the same in every language
        var pattern = new Regex(@"(?<![\w.:])(" + string.Join("|", attributes.Select(Regex.Escape)) + ")=\"([^\"{]*[A-Za-z]{2}[^\"]*)\"");
        var left = Sources("*.xaml").SelectMany(f => pattern.Matches(File.ReadAllText(f)).Select(m => $"{Path.GetFileName(f)}: {m.Value}"))
            .Where(m => !same.Any(s => m.EndsWith($"=\"{s}\"", StringComparison.Ordinal))).ToList();
        Assert.True(left.Count == 0, string.Join("\n", left));
    }

    [Theory]
    [InlineData("zh-CN", L.Chinese)]
    [InlineData("zh-TW", L.Chinese)]
    [InlineData("zh-Hant-HK", L.Chinese)]
    [InlineData("en-US", L.English)]
    [InlineData("fr-FR", L.French)]
    [InlineData("fr-CA", L.French)]
    [InlineData("fr", L.French)]
    [InlineData("frr-DE", L.English)] // North Frisian
    [InlineData("de-DE", L.English)]
    [InlineData("", L.English)]
    public void WindowsLanguagePicksOne(string windows, string expected) => Assert.Equal(expected, L.ForWindows(windows));

    [Fact]
    public void ChineseWordsDatesAndDays()
    {
        L.Use(L.Chinese);
        Assert.Equal("概览", L.T("Overview"));
        Assert.Equal("Chrome 上线了", L.F("{0} went online", "Chrome"));
        Assert.Equal("Not in the table", L.T("Not in the table"));
        var day = new DateTime(2026, 12, 6, 14, 5, 0);
        Assert.Equal("2026年12月6日", L.Date(day, "d MMM yyyy"));
        Assert.Equal("12月6日 星期日", L.Date(day, "dddd d MMM"));
        Assert.Equal("15 日", L.Ordinal(15));
        Assert.Equal("a、b", L.List(["a", "b"]));
        Assert.Equal("一。二。", L.Sentences("一。", "二。"));
        L.Use(L.English);
        Assert.Equal("6 Dec 2026", L.Date(day, "d MMM yyyy"));
        Assert.Equal("22nd", L.Ordinal(22));
        Assert.Equal("One. Two.", L.Sentences("One.", "Two."));
    }

    [Fact]
    public void FrenchWordsDatesNumbersAndSizes()
    {
        var day = new DateTime(2026, 12, 6, 14, 5, 0);
        var first = new DateTime(2026, 8, 1);
        L.Use(L.French);
        Assert.Equal("Aperçu", L.T("Overview"));
        Assert.Equal("Chrome s'est connecté à Internet", L.F("{0} went online", "Chrome"));
        Assert.Equal("6 déc. 2026, 14:05", L.Date(day, "d MMM yyyy, HH:mm"));
        Assert.Equal("dimanche 6 déc. 2026", L.Date(day, "dddd, d MMM yyyy"));
        Assert.Equal("samedi 1er août", L.Date(first, "dddd d MMMM"));
        Assert.Equal("1er août 2026", L.Date(first, "d MMM yyyy"));
        Assert.Equal("Août 2026", L.Capital(L.Date(first, "MMMM yyyy")));
        Assert.Equal("1er", L.Ordinal(1));
        Assert.Equal("15", L.Ordinal(15));
        Assert.Equal("1,5 Go", Bytes.Format(1610612736));
        Assert.Equal("0 o", Bytes.Format(0));
        Assert.Equal("1,50", L.Number(1.5, "0.00"));
        Assert.Equal("87\u00A0%", L.Percent(87));
        Assert.Equal("a, b", L.List(["a", "b"]));
        Assert.Equal("Un. Deux.", L.Sentences("Un.", "Deux."));
        var limit = AlertText.Of(new AlertInfo(2, 0, "limit", "", "", AlertText.LimitArgs("Monthly", 100, 51L << 30, 50L << 30, 1)));
        Assert.Equal("51 Go sur 50 Go utilisés ce mois-ci. Glass-Rea ne coupe pas votre connexion. Le compteur repart de zéro le 1er.", limit.Body);
        // An alert stored by an old version, in English words only.
        var old = new AlertInfo(1, 0, "limit", "80% of your daily limit used", "8.5 GB of 10 GB used today. The count starts again at midnight.");
        Assert.StartsWith("8,5 Go sur 10 Go", AlertText.Of(old).Body);
        L.Use(L.English);
        Assert.Equal("1.5 GB", Bytes.Format(1610612736));
        Assert.Equal("87%", L.Percent(87));
        Assert.Equal("December 2026", L.Capital(L.Date(day, "MMMM yyyy")));
    }

    [Fact]
    public void AnAlertIsWordedInTheAppsLanguageFromItsDetails()
    {
        var phone = new DeviceInfo("AA:BB:CC:DD:EE:01", "192.168.1.23", null, false, false, false, 0, 0, "Samsung", null, DeviceKinds.Phone, null);
        var args = AlertText.NewDeviceArgs(phone, moved: false);
        var english = AlertText.Of("new_device", args);
        Assert.Equal("Samsung phone joined your network", english.Title);

        L.Use(L.Chinese);
        var alert = new AlertInfo(1, 0, "new_device", english.Title, english.Body, args);
        Assert.Equal("Samsung 手机 加入了你的网络", AlertText.Of(alert).Title);
        Assert.Contains("192.168.1.23", AlertText.Of(alert).Body);
        var limit = AlertText.Of(new AlertInfo(2, 0, "limit", "", "", AlertText.LimitArgs("Monthly", 100, 51L << 30, 50L << 30, 15)));
        Assert.Equal("已达到每月限额", limit.Title);
        Assert.Contains("每月 15 日重新开始计数", limit.Body);
        // Words this version doesn't know stay as they were stored.
        Assert.Equal("Chrome is here", AlertText.Of(new AlertInfo(3, 0, "new_app", "Chrome is here", "First time.")).Title);
    }

    [Fact]
    public void AlertsFromBefore1215AreReadBackFromTheirEnglish()
    {
        // Stored as English words only, with no details: each is read back, then worded again.
        (string Kind, (string Title, string Body) Words)[] old =
        [
            ("new_app", AlertText.NewApp("Spotify", @"C:\Apps\Spotify.exe")),
            ("new_app", AlertText.NewApp(null, @"C:\x.exe")),
            ("new_device", AlertText.NewDevice("Galaxy-S23", "192.168.1.23", "AA:BB:CC:DD:EE:FF")),
            ("new_device", AlertText.NewDevice(null, "192.168.1.9", "AA:BB:CC:DD:EE:00")),
            ("new_device", AlertText.DeviceNewAddress("Omars-iPhone", "192.168.1.40", "AA:00:00:00:00:09")),
            ("device_left", AlertText.DeviceLeft("Omars-iPhone", "192.168.1.13", 27 * 3600 + 59)),
            ("device_back", AlertText.DeviceBack("Omars-iPhone", "192.168.1.13", 2 * 3600 + 5 * 60)),
            ("limit", AlertText.Limit("Daily", 80, 8L << 30, 10L << 30)),
            ("limit", AlertText.Limit("Monthly", 100, 51L << 30, 50L << 30, 31)),
            ("limit", AlertText.Limit("Monthly", 80, 4_000_000_000, 5_000_000_000, 15)),
        ];
        foreach (var (kind, words) in old)
        {
            var stored = new AlertInfo(1, 0, kind, words.Title, words.Body);
            Assert.NotNull(AlertText.Legacy(stored));
            Assert.Equal(words, AlertText.Of(stored)); // English reads the same as before
        }
        L.Use(L.Chinese);
        Assert.Equal("Spotify 上线了", AlertText.Of(new AlertInfo(1, 0, old[0].Kind, old[0].Words.Title, old[0].Words.Body)).Title);
        Assert.EndsWith(@"C:\Apps\Spotify.exe", AlertText.Of(new AlertInfo(1, 0, old[0].Kind, old[0].Words.Title, old[0].Words.Body)).Body);
        Assert.Equal("Omars-iPhone 回到了你的网络", AlertText.Of(new AlertInfo(1, 0, old[6].Kind, old[6].Words.Title, old[6].Words.Body)).Title);
        Assert.Contains("2 小时 5 分钟", AlertText.Of(new AlertInfo(1, 0, old[6].Kind, old[6].Words.Title, old[6].Words.Body)).Body);
        Assert.Equal("已用掉每日限额的 80%", AlertText.Of(new AlertInfo(1, 0, old[7].Kind, old[7].Words.Title, old[7].Words.Body)).Title);
    }

    [Fact]
    public void AStoredAlertIsWordedAsWhenItWasMade()
    {
        foreach (var (kind, args) in new (string, string[])[]
        {
            ("new_app", AlertText.NewAppArgs("Spotify", @"C:\Apps\Spotify.exe")),
            ("device_back", AlertText.PresenceArgs(new DeviceInfo("AA", "10.0.0.2", "Omars-iPhone", true, false, false, 0, 0), "10.0.0.9", 3 * 3600)),
            ("limit", AlertText.LimitArgs("Daily", 80, 8L << 30, 10L << 30, 1)),
        })
        {
            var stored = AlertText.Of(kind, args);
            Assert.Equal(stored, AlertText.Of(new AlertInfo(1, 0, kind, "", "", args)));
        }
        Assert.Equal("Omars-iPhone is back on your network",
            AlertText.Of("device_back", AlertText.PresenceArgs(new DeviceInfo("AA", "10.0.0.2", "Omars-iPhone", true, false, false, 0, 0), "10.0.0.9", 60)).Title);
    }
}
