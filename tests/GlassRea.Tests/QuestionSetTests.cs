using System.Text.Json;
using System.Text.Json.Nodes;
using GlassRea.Core.Survey;
using GlassRea.Core.Text;

namespace GlassRea.Tests;

/// <summary>The app reads question sets as the Worker checks them (survey/test/ask.test.ts uses the same sample).</summary>
[Collection("Language")]
public sealed class QuestionSetTests : IDisposable
{
    public void Dispose() => L.Use(L.English);

    private static readonly DateOnly Today = new(2026, 12, 14);
    private static readonly TimeSpan Settled = TimeSpan.FromSeconds(5);

    private static string Sample()
    {
        var dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, "GlassRea.slnx"))) dir = Path.GetDirectoryName(dir)!;
        return File.ReadAllText(Path.Combine(dir, "survey", "test", "question-set.json"));
    }

    private static string Changed(Action<JsonNode> change)
    {
        var node = JsonNode.Parse(Sample())!;
        change(node);
        return node.ToJsonString();
    }

    [Fact]
    public void TheSampleIsReadInTheAppsLanguage()
    {
        var set = QuestionSet.Parse(Sample())!;
        Assert.Equal("example-ideas", set.Id);
        Assert.Equal([QuestionType.Choice, QuestionType.Choices, QuestionType.Notes], set.Questions.Select(q => q.Type));
        Assert.Equal("A few questions", set.Title.ToString());
        L.Use(L.Chinese);
        Assert.Equal("几个问题", set.Title.ToString());
        L.Use(L.French);
        Assert.Equal("Quelques questions", set.Title.ToString());
    }

    [Fact]
    public void ASetThisVersionCantShowSafelyIsRefused()
    {
        Assert.Null(QuestionSet.Parse("not json"));
        Assert.Null(QuestionSet.Parse(Changed(n => n["title"]!.AsObject().Remove("zh-Hans"))));
        Assert.Null(QuestionSet.Parse(Changed(n => n["title"]!.AsObject().Remove("fr"))));
        Assert.Null(QuestionSet.Parse(Changed(n => n["message"]!["en"] = "Click <a href='x'>here</a>")));
        Assert.Null(QuestionSet.Parse(Changed(n => n["message"]!["en"] = "two\nlines")));
        Assert.Null(QuestionSet.Parse(Changed(n => n["questions"]![0]!["type"] = "slider")));
        Assert.Null(QuestionSet.Parse(Changed(n => n["questions"]![1]!["id"] = "use")));
        Assert.Null(QuestionSet.Parse(Changed(n => n["questions"]![2]!["options"] = new JsonArray())));
        Assert.Null(QuestionSet.Parse(Changed(n => n["id"] = "Not An Id")));
        Assert.Null(QuestionSet.Parse(Changed(n => n["title"]!["en"] = new string('x', 61))));
    }

    [Fact]
    public void OnlyWhatWasAnsweredIsSentInTheSetsTerms()
    {
        var set = QuestionSet.Parse(Sample())!;
        L.Use(L.Chinese);
        var json = JsonDocument.Parse(set.AnswerJson("1.2.16", true, new Dictionary<string, object>
        {
            ["use"] = "apps", ["next"] = new[] { "schedule", "reports", "nope" }, ["notes"] = "  很好  ", ["who"] = "x",
        })).RootElement;
        Assert.Equal("example-ideas", json.GetProperty("askId").GetString());
        Assert.Equal("store", json.GetProperty("channel").GetString());
        Assert.Equal("zh-Hans", json.GetProperty("language").GetString());
        var r = json.GetProperty("responses");
        Assert.Equal("apps", r.GetProperty("use").GetString());
        Assert.Equal(["reports", "schedule"], r.GetProperty("next").EnumerateArray().Select(e => e.GetString()!));
        Assert.Equal("很好", r.GetProperty("notes").GetString());
        Assert.False(r.TryGetProperty("who", out _));
        Assert.False(JsonDocument.Parse(set.AnswerJson("1.2.16", true, new Dictionary<string, object> { ["use"] = "nope" }))
            .RootElement.GetProperty("responses").TryGetProperty("use", out _));
        Assert.False(QuestionSet.HasAnswer(new Dictionary<string, object> { ["notes"] = " ", ["next"] = Array.Empty<string>() }));
    }

    [Fact]
    public void ANewSetIsANotificationFirstThenABarAWeekApartThreeTimes()
    {
        var fresh = new SetState(true, null, 0, false);
        Assert.False(SetAsk.Notify(2, fresh, Today)); // not before the third day of use
        Assert.True(SetAsk.Notify(3, fresh, Today));
        var notified = fresh with { Asked = Today, Times = 1 };
        Assert.False(SetAsk.Notify(3, notified, Today.AddDays(30)));
        Assert.False(SetAsk.Due(9, notified, Today.AddDays(6), Settled));
        Assert.True(SetAsk.Due(9, notified, Today.AddDays(7), Settled));
        Assert.False(SetAsk.Due(9, notified, Today.AddDays(7), Settled - TimeSpan.FromSeconds(1)));
        Assert.False(SetAsk.Due(9, notified with { Times = 3 }, Today.AddDays(30), Settled));
        Assert.False(SetAsk.Due(9, notified with { Done = true }, Today.AddDays(30), Settled));
        Assert.False(SetAsk.Due(9, SetState.None, Today, Settled)); // nothing open, or asks turned off
        Assert.True(SetAsk.Due(9, fresh, Today, Settled)); // notifications off: the bar offers it first
    }

    [Fact]
    public void OneAskADayTheSurveyFirstThenTheSetThenTheRating()
    {
        var set = new SetState(true, null, 0, false);
        Ask Next(bool surveyDone = true, DateOnly? ratingAsked = null, SetState? s = null) =>
            Asks.Next(true, 9, Today, Settled, ratingAsked, false, null, 0, surveyDone, s ?? set);
        Assert.Equal(Ask.Survey, Next(surveyDone: false));
        Assert.Equal(Ask.Questions, Next());
        Assert.Equal(Ask.Rating, Next(s: set with { Done = true }));
        Assert.Equal(Ask.None, Next(s: set with { Asked = Today, Times = 1 })); // notified today
        Assert.Equal(Ask.None, Next(ratingAsked: Today));
    }

    [Fact]
    public void NewsIsToldOnceBeforeAnyAskAndNotToThoseWhoSaidNo()
    {
        var updated = new NewsState(null, null, null);
        Ask Next(NewsState? news, DateOnly? ratingAsked = null, TimeSpan? inFront = null) =>
            Asks.Next(true, 9, Today, inFront ?? Settled, ratingAsked, false, null, 0, false, null, news);
        Assert.Equal(Ask.News, Next(updated));
        Assert.Equal(Ask.News, Next(updated with { Seen = "older news", Shown = Today.AddDays(-30) }));
        Assert.Equal(Ask.Survey, Next(updated with { Wanted = false }));
        Assert.Equal(Ask.None, Next(updated, inFront: Settled - TimeSpan.FromSeconds(1)));
        Assert.Equal(Ask.None, Next(updated, ratingAsked: Today));
        Assert.Equal(Ask.None, Next(new(News.Latest, Today, null))); // told today: no other ask until tomorrow
        Assert.Equal(Ask.Survey, Next(new(News.Latest, Today.AddDays(-1), null)));
        Assert.Equal(Ask.Survey, Next(null));
    }
}
