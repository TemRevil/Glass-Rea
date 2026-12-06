namespace GlassRea.Core.Rating;

/// <summary>
/// When the Store copy asks for a rating: once someone has used the window on <see cref="DaysOfUse"/> different days,
/// at most once a day after that, never again after a rating or "Don't ask again". It shows <see cref="Settled"/> after
/// the window comes to the front, since people often open it only for a moment (the app decides that moment,
/// <c>Core/Survey/Asks.cs</c>).
/// </summary>
public static class RatingAsk
{
    public const int DaysOfUse = 3;
    public static readonly TimeSpan Settled = TimeSpan.FromSeconds(5);

    /// <summary>Days of use, counting today once however often the window opens.</summary>
    public static int CountDay(int days, DateOnly? lastUsed, DateOnly today) => lastUsed == today ? days : days + 1;

    public static bool Due(int daysUsed, DateOnly? lastAsked, bool finished, DateOnly today, TimeSpan inFront) =>
        !finished && daysUsed >= DaysOfUse && (lastAsked is not { } asked || asked < today) && inFront >= Settled;
}
