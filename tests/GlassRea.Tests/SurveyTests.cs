using System.Text.Json;
using GlassRea.Core.Rating;
using GlassRea.Core.Survey;

namespace GlassRea.Tests;

public class SurveyTests
{
    private static readonly DateOnly Today = new(2026, 12, 6);
    private static readonly TimeSpan Settled = RatingAsk.Settled;

    private static JsonElement Sent(bool? more, string[] languages, string other = "", string notes = "", bool store = true, bool? asks = null) =>
        JsonDocument.Parse(SurveyForm.Json("1.2.13", store, more, languages, other, asks, notes)).RootElement;

    [Fact]
    public void TheFormComesFromTheWorkersFile()
    {
        Assert.Equal(18, SurveyForm.Languages.Count);
        Assert.Equal("ar", SurveyForm.Languages[0].Id);
        Assert.StartsWith("Arabic", SurveyForm.Languages[0].Name);
        Assert.Equal(2000, SurveyForm.NotesMax);
        Assert.Equal(60, SurveyForm.OtherLanguageMax);
        Assert.Equal(SurveyForm.Languages.Count, SurveyForm.Languages.Select(l => l.Id).Distinct().Count());
    }

    [Fact]
    public void TheAnswerHasTheFieldsTheWorkerReads()
    {
        var json = Sent(true, ["fr", "ar"], " Swahili ", " Nice. ", asks: false);
        Assert.Equal(["version", "channel", "moreLanguages", "languages", "otherLanguage", "moreAsks", "notes"],
            json.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Equal("1.2.13", json.GetProperty("version").GetString());
        Assert.Equal("store", json.GetProperty("channel").GetString());
        Assert.True(json.GetProperty("moreLanguages").GetBoolean());
        Assert.Equal(["ar", "fr"], json.GetProperty("languages").EnumerateArray().Select(e => e.GetString()!).ToArray());
        Assert.Equal("Swahili", json.GetProperty("otherLanguage").GetString());
        Assert.False(json.GetProperty("moreAsks").GetBoolean());
        Assert.Equal(JsonValueKind.Null, Sent(true, []).GetProperty("moreAsks").ValueKind);
        Assert.Equal("Nice.", json.GetProperty("notes").GetString());
        Assert.Equal("setup", Sent(false, [], store: false).GetProperty("channel").GetString());
    }

    [Fact]
    public void EnglishIsFineSendsNoLanguagesEvenIfSomeWereTicked()
    {
        var json = Sent(false, ["ar"], "Swahili", "Notes stay.");
        Assert.False(json.GetProperty("moreLanguages").GetBoolean());
        Assert.Equal(0, json.GetProperty("languages").GetArrayLength());
        Assert.Equal("", json.GetProperty("otherLanguage").GetString());
        Assert.Equal("Notes stay.", json.GetProperty("notes").GetString());
    }

    [Fact]
    public void AnUnansweredLanguageQuestionSendsNullAndNoLanguages()
    {
        var json = Sent(null, ["ar"], "Swahili", "Just a note.");
        Assert.Equal(JsonValueKind.Null, json.GetProperty("moreLanguages").ValueKind);
        Assert.Equal(0, json.GetProperty("languages").GetArrayLength());
        Assert.Equal("", json.GetProperty("otherLanguage").GetString());
    }

    [Fact]
    public void SendNeedsAnAnswerOrNotes()
    {
        Assert.False(SurveyForm.HasAnswer(null, null, "  "));
        Assert.True(SurveyForm.HasAnswer(null, null, "Hi"));
        Assert.True(SurveyForm.HasAnswer(false, null, ""));
        Assert.True(SurveyForm.HasAnswer(true, null, ""));
        Assert.True(SurveyForm.HasAnswer(null, false, ""));
    }

    [Fact]
    public void UnknownLanguagesAreLeftOut()
    {
        Assert.Equal(["ar"], Sent(true, ["xx", "ar"]).GetProperty("languages").EnumerateArray().Select(e => e.GetString()!).ToArray());
    }

    [Fact]
    public void LongTextIsCutToTheWorkersLimits()
    {
        Assert.Equal(SurveyForm.NotesMax, Sent(false, [], notes: new string('a', 5000)).GetProperty("notes").GetString()!.Length);
        Assert.Equal(SurveyForm.OtherLanguageMax, Sent(true, [], new string('b', 500)).GetProperty("otherLanguage").GetString()!.Length);
    }

    [Fact]
    public void NotBeforeTheFifthDayOfUse()
    {
        Assert.False(SurveyAsk.Due(4, null, 0, false, Today, Settled));
        Assert.True(SurveyAsk.Due(5, null, 0, false, Today, Settled));
    }

    [Fact]
    public void AWeekAfterTheLastAsk()
    {
        Assert.False(SurveyAsk.Due(9, Today.AddDays(-6), 1, false, Today, Settled));
        Assert.True(SurveyAsk.Due(9, Today.AddDays(-7), 1, false, Today, Settled));
    }

    [Fact]
    public void ThreeAsksAtMost()
    {
        Assert.True(SurveyAsk.Due(30, Today.AddDays(-30), 2, false, Today, Settled));
        Assert.False(SurveyAsk.Due(30, Today.AddDays(-30), 3, false, Today, Settled));
    }

    private static Ask Next(bool store = true, DateOnly? ratingAsked = null, bool ratingDone = false, DateOnly? surveyAsked = null,
        int surveyAsks = 0, bool surveyDone = false, int daysUsed = 9, TimeSpan? inFront = null) =>
        Asks.Next(store, daysUsed, Today, inFront ?? Settled, ratingAsked, ratingDone, surveyAsked, surveyAsks, surveyDone);

    [Fact]
    public void BothComeFiveSecondsAfterTheWindowOpens()
    {
        Assert.Equal(TimeSpan.FromSeconds(5), RatingAsk.Settled);
        Assert.Equal(TimeSpan.FromSeconds(5), SurveyAsk.Settled);
        Assert.Equal(Ask.None, Next(inFront: TimeSpan.FromSeconds(4)));
        Assert.Equal(Ask.Survey, Next(inFront: TimeSpan.FromSeconds(5)));
        Assert.Equal(Ask.Rating, Next(inFront: TimeSpan.FromSeconds(5), surveyDone: true));
    }

    [Fact]
    public void TheSurveyGoesBeforeADailyRatingAsk()
    {
        Assert.Equal(Ask.Survey, Next(ratingAsked: Today.AddDays(-1)));
        Assert.Equal(Ask.Rating, Next(ratingAsked: Today.AddDays(-1), surveyDone: true));
        Assert.Equal(Ask.Rating, Next(surveyAsked: Today.AddDays(-2)));
    }

    [Fact]
    public void OneAskADay()
    {
        Assert.Equal(Ask.None, Next(ratingAsked: Today));
        Assert.Equal(Ask.None, Next(surveyAsked: Today, surveyDone: true));
    }

    [Fact]
    public void OnlyTheStoreCopyAsksForARating()
    {
        Assert.Equal(Ask.None, Next(store: false, surveyDone: true));
        Assert.Equal(Ask.Survey, Next(store: false));
    }

    [Fact]
    public void NeverAgainOnceSentOrRefused()
    {
        Assert.False(SurveyAsk.Due(9, null, 0, true, Today, Settled));
    }

    [Fact]
    public void OnlyOnceTheWindowHasBeenInFrontAWhile()
    {
        Assert.False(SurveyAsk.Due(9, null, 0, false, Today, SurveyAsk.Settled - TimeSpan.FromSeconds(1)));
        Assert.True(SurveyAsk.Due(9, null, 0, false, Today, SurveyAsk.Settled));
    }
}
