using GlassRea.Core.Rating;

namespace GlassRea.Core.Survey;

public enum Ask { None, Rating, Survey }

/// <summary>
/// Which bar, if any, opens: checked 5 seconds after the window comes to the front, and as a tab is clicked. One ask a
/// day at most. The survey goes first when it's due, since it's
/// asked only a few times while the Store copy's rating is asked daily and would otherwise always take the day.
/// </summary>
public static class Asks
{
    public static Ask Next(
        bool store, int daysUsed, DateOnly today, TimeSpan inFront,
        DateOnly? ratingAsked, bool ratingDone,
        DateOnly? surveyAsked, int surveyAsks, bool surveyDone)
    {
        if (ratingAsked == today || surveyAsked == today) return Ask.None;
        if (SurveyAsk.Due(daysUsed, surveyAsked, surveyAsks, surveyDone, today, inFront)) return Ask.Survey;
        if (store && RatingAsk.Due(daysUsed, ratingAsked, ratingDone, today, inFront)) return Ask.Rating;
        return Ask.None;
    }
}
