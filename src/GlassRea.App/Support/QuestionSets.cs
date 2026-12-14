using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using GlassRea.Core.Paths;
using GlassRea.Core.Survey;
using GlassRea.Core.Text;

namespace GlassRea.App.Support;

/// <summary>
/// Questions offered without an update (Core/Survey/QuestionSet.cs). Once a day, while Settings > Notifications >
/// Questions to improve Glass-Rea is on, asks the survey Worker for the open set (a GET that sends only the version, as
/// every web request does its address); a new one is offered first as a Windows notification, then in the window's bar
/// (Core/Survey/Asks.cs). Answers are sent only on Send, never retried. PRIVACY.md says all this.
/// </summary>
public static class QuestionSets
{
    private const string Address = "https://glass-rea.temrevil.workers.dev/asks/";
    private static readonly TimeSpan Every = TimeSpan.FromDays(1);
    private static readonly string CacheFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Glass-Rea", "questions.json");
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Glass-Rea", Updater.Current.ToString(3)));
        return http;
    }

    /// <summary>The open set, as last fetched; null when there's none.</summary>
    public static QuestionSet? Current { get; private set; }

    /// <summary>Where <see cref="Current"/> stands here; nothing to offer while asks are off.</summary>
    public static SetState State
    {
        get
        {
            var p = Preferences.State;
            return Current is { } set && Preferences.QuestionsAllowed && p.SetId == set.Id
                ? new SetState(true, p.SetAsked, p.SetAsks, p.SetDone)
                : SetState.None;
        }
    }

    /// <summary>Loads the last set, then looks for a new one each day; <paramref name="offer"/> shows a set's first offer.</summary>
    public static async Task Watch(Action<QuestionSet> offer, CancellationToken ct)
    {
        try { if (File.Exists(CacheFile)) Current = QuestionSet.Parse(await File.ReadAllTextAsync(CacheFile, ct)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        while (!ct.IsCancellationRequested)
        {
            if (Preferences.QuestionsAllowed && DateTimeOffset.UtcNow.ToUnixTimeSeconds() - Preferences.State.LastSetCheck >= Every.TotalSeconds)
                await Check(ct);
            var today = DateOnly.FromDateTime(DateTime.Now);
            // With notifications off, the bar offers it first instead.
            if (Current is { } set && Preferences.State.ShowNotifications && SetAsk.Notify(Preferences.State.DaysUsed, State, today))
            {
                Offered(today);
                offer(set);
            }
            try { await Task.Delay(TimeSpan.FromHours(1), ct); } catch (OperationCanceledException) { }
        }
    }

    private static async Task Check(CancellationToken ct)
    {
        try
        {
            using var response = await Http.GetAsync(Address + "current", ct);
            if (response.StatusCode == HttpStatusCode.NoContent) Keep(null, null);
            else if (response.IsSuccessStatusCode)
            {
                var json = await response.Content.ReadAsStringAsync(ct);
                if (QuestionSet.Parse(json) is { } set) Keep(set, json);
                else Log.Warn("Questions", "The open question set isn't one this version can show");
            }
            else { Log.Warn("Questions", $"Looking for questions: {(int)response.StatusCode}"); return; }
            Preferences.Update(s => s.LastSetCheck = DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { } // offline: try again in an hour
    }

    private static void Keep(QuestionSet? set, string? json)
    {
        Current = set;
        try
        {
            if (json is null) File.Delete(CacheFile);
            else { Directory.CreateDirectory(Path.GetDirectoryName(CacheFile)!); File.WriteAllText(CacheFile, json); }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        if (set is not null && Preferences.State.SetId != set.Id)
            Preferences.Update(s => { s.SetId = set.Id; s.SetAsked = null; s.SetAsks = 0; s.SetDone = false; });
    }

    /// <summary>The set was offered today, by notification or bar.</summary>
    public static void Offered(DateOnly today) => Preferences.Update(s => { s.SetAsked = today; s.SetAsks++; });

    /// <summary>Answered, or "Don't ask again": it isn't offered again.</summary>
    public static void Finish() => Preferences.Update(s => s.SetDone = true);

    /// <summary>Null once the answers are kept; otherwise what to tell the person.</summary>
    public static async Task<string?> Send(QuestionSet set, IReadOnlyDictionary<string, object> responses)
    {
        var json = set.AnswerJson(Updater.Current.ToString(3), Packaging.IsPackaged, responses);
        try
        {
            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            using var response = await Http.PostAsync(Address + "answers", content);
            if (response.IsSuccessStatusCode) return null;
            var error = ErrorOf(await response.Content.ReadAsStringAsync());
            Log.Warn("Questions", $"Not kept: {(int)response.StatusCode} {error}");
            if (response.StatusCode == HttpStatusCode.Gone) Finish();
            return (int)response.StatusCode is 429 or 410 && error is not null
                ? L.T(error)
                : L.T("The survey couldn't take your answers right now. Please try again later.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            Log.Warn("Questions", "Couldn't reach the survey", ex);
            return L.T("Couldn't reach the survey. Check your internet connection and try again.");
        }
    }

    private static string? ErrorOf(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;
        }
        catch (JsonException) { return null; }
    }
}
