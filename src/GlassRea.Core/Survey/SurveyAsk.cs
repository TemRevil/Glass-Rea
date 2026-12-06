namespace GlassRea.Core.Survey;

/// <summary>
/// When the app asks, in a bar, for the survey: from the fifth day it's used, a week after the last ask, three times at
/// most, <see cref="Settled"/> after the window comes to the front, as the rating bar. Sending it or "Don't ask again"
/// ends it. <see cref="Asks"/> keeps it and the rating bar to one a day.
/// </summary>
public static class SurveyAsk
{
    public const int DaysOfUse = 5;
    public const int DaysBetween = 7;
    public const int MostAsks = 3;
    public static readonly TimeSpan Settled = Rating.RatingAsk.Settled;

    public static bool Due(int daysUsed, DateOnly? lastAsked, int timesAsked, bool done, DateOnly today, TimeSpan inFront) =>
        !done
        && daysUsed >= DaysOfUse
        && timesAsked < MostAsks
        && (lastAsked is not { } asked || today.DayNumber - asked.DayNumber >= DaysBetween)
        && inFront >= Settled;
}
