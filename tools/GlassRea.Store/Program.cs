using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using GlassRea.Core.Paths;
using GlassRea.Store;

// Sends a Glass-Rea version to the Microsoft Store. Run from anywhere in the repo:
//   dotnet run --project tools/GlassRea.Store -- check
//       Checks store/listing.json and the version's CHANGELOG.md section against the Store's limits. Needs nothing else.
//   dotnet run --project tools/GlassRea.Store -- submit <package.msix> [--draft]
//       Makes a new submission from the last published one with this package, the listing text and "What's new", and
//       sends it for certification. --draft leaves it in Partner Center unsent instead. Needs the environment variables
//       STORE_TENANT_ID, STORE_CLIENT_ID and STORE_CLIENT_SECRET (a Microsoft Entra application added to Partner Center
//       with the Manager role).
//   dotnet run --project tools/GlassRea.Store -- preview <submission.json> <package.msix>
//       Prints what submit would send, given a submission as the Store's API returns it. Needs no sign-in.
Console.OutputEncoding = System.Text.Encoding.UTF8; // "What's new" has bullets
try
{
    var root = Root();
    var version = Props(root);
    var command = args.FirstOrDefault();
    var listings = Listings.Load(Path.Combine(root, "store", "listing.json"));
    var whatsNew = Listings.WhatsNew(File.ReadAllText(Path.Combine(root, "CHANGELOG.md")), version);
    var packageVersion = new Version(version + ".0"); // the Store wants four parts, the last one 0

    switch (command)
    {
        case "check" when args.Length == 1:
            Console.WriteLine($"store/listing.json and \"What's new\" for {version} are within the Store's limits:\n\n{whatsNew}");
            return 0;

        case "preview" when args.Length == 3:
        {
            var submission = JsonNode.Parse(File.ReadAllText(args[1])) as JsonObject ?? throw new StoreException($"{args[1]} isn't a JSON object.");
            Submission.Apply(submission, listings, whatsNew, Path.GetFileName(args[2]), packageVersion);
            Console.WriteLine(submission.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            return 0;
        }

        case "submit" when args.Length is 2 or 3 && (args.Length == 2 || args[2] == "--draft"):
            await Submit(args[1], args.Length == 3, listings, whatsNew, packageVersion);
            return 0;

        default:
            Console.Error.WriteLine("Use: check | submit <package.msix> [--draft] | preview <submission.json> <package.msix>");
            return 2;
    }
}
catch (StoreException e)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}

static async Task Submit(string package, bool draft, Dictionary<string, Listing> listings, string whatsNew, Version packageVersion)
{
    CheckPackage(package, packageVersion);
    using var api = new StoreApi(Env("STORE_TENANT_ID"), Env("STORE_CLIENT_ID"), Env("STORE_CLIENT_SECRET"));
    const string app = $"applications/{Packaging.StoreProductId}";

    // One submission at a time. One in progress is never deleted here: it may hold changes made by hand in Partner
    // Center. Only the draft an earlier --draft run left for this package is picked up, and sent.
    var current = await api.Send(HttpMethod.Get, app);
    if (Submission.Child<JsonObject>(current, "pendingApplicationSubmission") is { } pending)
    {
        var pendingId = Submission.Str(pending, "id");
        var existing = await api.Send(HttpMethod.Get, $"{app}/submissions/{pendingId}");
        if (!Submission.IsDraftOf(existing, Path.GetFileName(package)))
            throw new StoreException($"Partner Center already has a submission in progress ({pendingId}). Wait for it to finish, or send or " +
                "delete it there (Apps and games > Glass-Rea), then run this again.");
        if (draft)
        {
            Console.WriteLine($"Draft {pendingId} for this version is already in Partner Center. Run this again with draft off to send it.");
            return;
        }
        Console.WriteLine($"Sending the draft prepared earlier ({pendingId}), with the text it was prepared with.");
        await Commit(api, app, pendingId!);
        return;
    }

    Console.WriteLine("Making a new submission from the last published one...");
    var submission = await api.Send(HttpMethod.Post, $"{app}/submissions");
    var id = Submission.Str(submission, "id") ?? throw new StoreException("The Store's new submission has no id.");
    var uploadUrl = Submission.Str(submission, "fileUploadUrl") ?? throw new StoreException("The Store's new submission has no upload address.");
    try
    {
        Submission.Apply(submission, listings, whatsNew, Path.GetFileName(package), packageVersion);
        await api.Send(HttpMethod.Put, $"{app}/submissions/{id}", submission);
        Console.WriteLine($"Uploading {Path.GetFileName(package)}...");
        await api.Upload(uploadUrl, package);
    }
    catch
    {
        // Ours and unsent: removed so the next run isn't stopped by it.
        try { await api.Send(HttpMethod.Delete, $"{app}/submissions/{id}"); } catch (StoreException) { }
        throw;
    }

    if (draft)
    {
        Console.WriteLine($"Draft {id} is ready in Partner Center (Apps and games > Glass-Rea) and was not sent. Look it over there " +
            "without changing anything (a change there stops it being sent from here), then run this again with draft off to send it.");
        return;
    }
    await Commit(api, app, id);
}

static async Task Commit(StoreApi api, string app, string id)
{
    Console.WriteLine("Sending it for certification...");
    await api.Send(HttpMethod.Post, $"{app}/submissions/{id}/commit");
    var until = DateTime.UtcNow.AddHours(1);
    while (true)
    {
        await Task.Delay(TimeSpan.FromSeconds(30));
        var status = await api.Send(HttpMethod.Get, $"{app}/submissions/{id}/status");
        var state = Submission.Str(status, "status");
        if (state == "CommitStarted" && DateTime.UtcNow < until) continue;
        if (state == "CommitStarted") throw new StoreException($"Submission {id} is still being taken in after an hour; check Partner Center.");
        if (state == "CommitFailed")
        {
            var errors = (Submission.Child<JsonObject>(status, "statusDetails") is { } d ? Submission.Child<JsonArray>(d, "errors") : null)?
                .OfType<JsonObject>().Select(e => $"{Submission.Str(e, "code")}: {Submission.Str(e, "details")}") ?? [];
            throw new StoreException($"The Store refused submission {id}:\n- " + string.Join("\n- ", errors));
        }
        Console.WriteLine($"Submission {id} was taken in: {state}. Certification usually takes up to three business days; Partner Center emails the result.");
        return;
    }
}

// The package must be the one built for this version, for this Store identity.
static void CheckPackage(string package, Version expected)
{
    if (!File.Exists(package)) throw new StoreException($"{package} doesn't exist.");
    using var zip = ZipFile.OpenRead(package);
    var entry = zip.GetEntry("AppxManifest.xml") ?? throw new StoreException($"{package} has no AppxManifest.xml; is it an .msix?");
    using var stream = entry.Open();
    var identity = XDocument.Load(stream).Root?.Elements().FirstOrDefault(e => e.Name.LocalName == "Identity")
        ?? throw new StoreException($"{package}'s manifest has no Identity.");
    var name = (string?)identity.Attribute("Name");
    var version = (string?)identity.Attribute("Version");
    var storeName = Packaging.StoreFamily[..Packaging.StoreFamily.LastIndexOf('_')];
    if (name != storeName || version != expected.ToString())
        throw new StoreException($"{package} is {name} {version}; expected {storeName} {expected}.");
}

static string Env(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v
    : throw new StoreException($"{name} isn't set. It comes from the repository's secrets; see .github/workflows/store.yml.");

static string Root()
{
    for (var dir = new DirectoryInfo(Environment.CurrentDirectory); dir != null; dir = dir.Parent)
        if (File.Exists(Path.Combine(dir.FullName, "GlassRea.slnx"))) return dir.FullName;
    throw new StoreException("Run this from inside the Glass-Rea repository.");
}

static string Props(string root) =>
    XDocument.Load(Path.Combine(root, "Directory.Build.props")).Descendants("Version").FirstOrDefault()?.Value
        ?? throw new StoreException("Directory.Build.props has no <Version>.");
