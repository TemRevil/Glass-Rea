using GlassRea.Core.Rating;

namespace GlassRea.Core.Survey;

public enum Ask { None, News, Rating, Survey, Questions }

/// <summary>What this PC has been told of what's new, kept in the app's preferences.</summary>
/// <param name="Seen">The id of the last piece of news shown, or already there when the app was first used.</param>
/// <param name="Shown">The day it was shown.</param>
/// <param name="Wanted">The survey's answer on being told what's new now and then; null until answered.</param>
public sealed record NewsState(string? Seen, DateOnly? Shown, bool? Wanted)
{
    public static readonly NewsState None = new(News.Latest, null, null);
}

/// <summary>
/// The one piece of news the window tells in a bar (NewsBar in MainWindow.xaml), once. Someone who told the survey not
/// to say what's new never sees it, and neither does anyone who first used the app with it already in.
/// </summary>
public static class News
{
    /// <summary>Change it with the bar's words, and everyone is told once more.</summary>
    public const string Latest = "french";

    public static bool Due(NewsState s, TimeSpan inFront) => s.Seen != Latest && s.Wanted != false && inFront >= RatingAsk.Settled;
}

/// <summary>Where a question set (<see cref="QuestionSet"/>) stands on this PC, kept in the app's preferences.</summary>
/// <param name="Ready">A set is open, its questions are here, and the person lets Glass-Rea ask.</param>
/// <param name="Asked">The last day it was offered, by notification or bar.</param>
/// <param name="Times">How many times it has been offered.</param>
/// <param name="Done">Answered, or "Don't ask again".</param>
public sealed record SetState(bool Ready, DateOnly? Asked, int Times, bool Done)
{
    public static readonly SetState None = new(false, null, 0, false);
}

/// <summary>
/// When a question set is offered: once someone has used the window on 3 days, first as one Windows notification (when
/// notifications are on), then in a bar, a week apart, three times in all. Answering or "Don't ask again" ends it.
/// </summary>
public static class SetAsk
{
    public const int DaysOfUse = 3;
    public const int DaysBetween = 7;
    public const int MostAsks = 3;

    public static bool Due(int daysUsed, SetState s, DateOnly today, TimeSpan inFront) =>
        Open(daysUsed, s, today) && inFront >= RatingAsk.Settled;

    /// <summary>The set's first offer is a notification, on whatever day it arrives, window open or not.</summary>
    public static bool Notify(int daysUsed, SetState s, DateOnly today) => Open(daysUsed, s, today) && s.Times == 0;

    private static bool Open(int daysUsed, SetState s, DateOnly today) =>
        s.Ready && !s.Done && daysUsed >= DaysOfUse && s.Times < MostAsks
        && (s.Asked is not { } asked || today.DayNumber - asked.DayNumber >= DaysBetween);
}

/// <summary>
/// Which bar, if any, opens: checked 5 seconds after the window comes to the front, and as a tab is clicked. One ask a
/// day at most, news included. News goes first, as it's told once; then the survey when it's due, then a question set, since both are asked only a few times while
/// the Store copy's rating is asked daily and would otherwise always take the day.
/// </summary>
public static class Asks
{
    public static Ask Next(
        bool store, int daysUsed, DateOnly today, TimeSpan inFront,
        DateOnly? ratingAsked, bool ratingDone,
        DateOnly? surveyAsked, int surveyAsks, bool surveyDone,
        SetState? set = null, NewsState? news = null)
    {
        set ??= SetState.None;
        news ??= NewsState.None;
        if (ratingAsked == today || surveyAsked == today || set.Asked == today || news.Shown == today) return Ask.None;
        if (News.Due(news, inFront)) return Ask.News;
        if (SurveyAsk.Due(daysUsed, surveyAsked, surveyAsks, surveyDone, today, inFront)) return Ask.Survey;
        if (SetAsk.Due(daysUsed, set, today, inFront)) return Ask.Questions;
        if (store && RatingAsk.Due(daysUsed, ratingAsked, ratingDone, today, inFront)) return Ask.Rating;
        return Ask.None;
    }
}
