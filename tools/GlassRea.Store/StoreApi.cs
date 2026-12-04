using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace GlassRea.Store;

/// <summary>
/// The Microsoft Store submission API (https://learn.microsoft.com/windows/uwp/monetize/create-and-manage-submissions-using-windows-store-services),
/// signed in as the Microsoft Entra application added to Partner Center with the Manager role.
/// </summary>
internal sealed class StoreApi(string tenant, string clientId, string secret) : IDisposable
{
    private const string Api = "https://manage.devcenter.microsoft.com/v1.0/my/";
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(5) };
    private string? _token;
    private DateTime _tokenUntil;

    public async Task<JsonObject> Send(HttpMethod method, string path, JsonNode? body = null)
    {
        // A POST (new submission, commit) isn't sent twice: the first may have worked before the answer was lost.
        var response = await Retry(async () =>
        {
            using var request = new HttpRequestMessage(method, Api + path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await Token());
            if (body != null) request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
            return await _http.SendAsync(request);
        }, method == HttpMethod.Post ? 1 : 5);
        var text = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
            throw new StoreException($"The Store answered {(int)response.StatusCode} {response.StatusCode} to {method} {path}: {text}");
        return text.Length == 0 ? [] : JsonNode.Parse(text) as JsonObject ?? throw new StoreException($"The Store's answer to {path} isn't an object.");
    }

    /// <summary>
    /// Puts the package in the submission's upload slot, zipped as the API wants (the package at the zip's root, under
    /// the name the submission gives it). Sent in blocks: one request for a 100 MB file is refused by older blob versions.
    /// </summary>
    public async Task Upload(string uploadUrl, string package)
    {
        var zip = Path.Combine(Path.GetTempPath(), $"glassrea-store-{Guid.NewGuid():N}.zip");
        try
        {
            using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
                archive.CreateEntryFromFile(package, Path.GetFileName(package), CompressionLevel.NoCompression); // already compressed
            await using var file = File.OpenRead(zip);
            var ids = new List<string>();
            var buffer = new byte[8 * 1024 * 1024];
            int read;
            while ((read = await file.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false)) > 0)
            {
                var id = Convert.ToBase64String(BitConverter.GetBytes(ids.Count).Concat(new byte[4]).ToArray());
                var chunk = buffer[..read];
                await Blob(uploadUrl, $"comp=block&blockid={Uri.EscapeDataString(id)}", () => new ByteArrayContent(chunk));
                ids.Add(id);
                Console.WriteLine($"  uploaded {file.Position / 1024 / 1024:N0} of {file.Length / 1024 / 1024:N0} MB");
            }
            var list = "<?xml version=\"1.0\" encoding=\"utf-8\"?><BlockList>" + string.Concat(ids.Select(i => $"<Latest>{i}</Latest>")) + "</BlockList>";
            await Blob(uploadUrl, "comp=blocklist", () => new StringContent(list, Encoding.UTF8, "application/xml"));
        }
        finally { File.Delete(zip); }
    }

    private async Task Blob(string url, string query, Func<HttpContent> content)
    {
        var response = await Retry(() =>
        {
            var request = new HttpRequestMessage(HttpMethod.Put, url + (url.Contains('?') ? "&" : "?") + query) { Content = content() };
            request.Headers.Add("x-ms-version", "2021-08-06");
            return _http.SendAsync(request);
        });
        if (!response.IsSuccessStatusCode)
            throw new StoreException($"The upload was refused: {(int)response.StatusCode} {response.StatusCode} {await response.Content.ReadAsStringAsync()}");
    }

    /// <summary>Tries again on throttling, server errors and dropped connections; anything else is answered at once.</summary>
    private static async Task<HttpResponseMessage> Retry(Func<Task<HttpResponseMessage>> send, int attempts = 5)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var response = await send();
                if (attempt >= attempts || (response.StatusCode != HttpStatusCode.TooManyRequests && (int)response.StatusCode < 500)) return response;
                response.Dispose();
            }
            catch (HttpRequestException) when (attempt < attempts) { }
            catch (TaskCanceledException) when (attempt < attempts) { }
            await Task.Delay(TimeSpan.FromSeconds(10 * attempt));
        }
    }

    /// <summary>A token lasts 60 minutes; a fresh one is taken 10 minutes before, since polling can outlast one.</summary>
    private async Task<string> Token()
    {
        if (_token != null && DateTime.UtcNow < _tokenUntil) return _token;
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = clientId,
            ["client_secret"] = secret,
            ["resource"] = "https://manage.devcenter.microsoft.com",
        });
        var response = await Retry(() => _http.PostAsync($"https://login.microsoftonline.com/{Uri.EscapeDataString(tenant)}/oauth2/token", form));
        var text = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
            throw new StoreException($"Microsoft refused the sign-in ({(int)response.StatusCode}). Check the STORE_TENANT_ID, STORE_CLIENT_ID and " +
                $"STORE_CLIENT_SECRET secrets; a client secret expires, and a new one is made in Partner Center. Answer: {text}");
        _token = JsonNode.Parse(text)?["access_token"]?.GetValue<string>() ?? throw new StoreException("Microsoft's sign-in answer has no token.");
        _tokenUntil = DateTime.UtcNow.AddMinutes(50);
        return _token;
    }

    public void Dispose() => _http.Dispose();
}
