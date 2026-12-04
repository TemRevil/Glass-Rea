namespace GlassRea.Core.Rating;

/// <summary>
/// When the Store copy asks for a rating: once someone has used the window on <see cref="DaysOfUse"/> different days,
/// at most once a day after that, never again after a rating or "Don't ask again". Within a day it waits until the
/// window has been in front for <see cref="Settled"/>, and then only as the person moves to another page (the app
/// decides that moment), so it never lands in the middle of what they're reading.
/// </summary>
public static class RatingAsk
{
    public const int DaysOfUse = 3;
    public static readonly TimeSpan Settled = TimeSpan.FromMinutes(2);

    /// <summary>Days of use, counting today once however often the window opens.</summary>
    public static int CountDay(int days, DateOnly? lastUsed, DateOnly today) => lastUsed == today ? days : days + 1;

    public static bool Due(int daysUsed, DateOnly? lastAsked, bool finished, DateOnly today, TimeSpan inFront) =>
        !finished && daysUsed >= DaysOfUse && (lastAsked is not { } asked || asked < today) && inFront >= Settled;
}
