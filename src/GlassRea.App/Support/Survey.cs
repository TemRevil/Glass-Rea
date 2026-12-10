using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using GlassRea.Core.Paths;
using GlassRea.Core.Survey;
using GlassRea.Core.Text;

namespace GlassRea.App.Support;

/// <summary>
/// Sends the survey (Controls/SurveyDialog.cs) to Glass-Rea's Cloudflare Worker (<c>survey/</c> in the repository), only
/// when Send is clicked. Nothing is retried or sent later on its own.
/// </summary>
public static class Survey
{
    private const string Address = "https://glass-rea.temrevil.workers.dev/answers";
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Glass-Rea", Updater.Current.ToString(3)));
        return http;
    }

    /// <summary>Null once the answers are kept; otherwise what to tell the person.</summary>
    public static async Task<string?> Send(bool? moreLanguages, IEnumerable<string> languages, string otherLanguage, bool? moreAsks, string notes)
    {
        var json = SurveyForm.Json(Updater.Current.ToString(3), Packaging.IsPackaged, moreLanguages, languages, otherLanguage, moreAsks, notes);
        try
        {
            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            using var response = await Http.PostAsync(Address, content);
            if (response.IsSuccessStatusCode) return null;
            var error = ErrorOf(await response.Content.ReadAsStringAsync());
            Log.Warn("Survey", $"Not kept: {(int)response.StatusCode} {error}");
            return (int)response.StatusCode == 429 && error is not null
                ? L.T(error)
                : L.T("The survey couldn't take your answers right now. Please try again later.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            Log.Warn("Survey", "Couldn't reach the survey", ex);
            return L.T("Couldn't reach the survey. Check your internet connection and try again.");
        }
    }

    /// <summary>The Worker's reason, from <c>{"error": "..."}</c>.</summary>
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
