using System.IO.Compression;
using System.Xml.Linq;
using GlassRea.Core.Paths;
using GlassRea.Store;

// Gets a Glass-Rea version ready for the Microsoft Store. Run from anywhere in the repo:
//   dotnet run --project tools/GlassRea.Store -- check
//       Checks store/listing.json and the version's CHANGELOG.md section against the Store's limits.
//   dotnet run --project tools/GlassRea.Store -- kit <package.msix> <folder>
//       Makes the upload kit in <folder>: the package, checked to be this version's, and "Store update.txt" with the
//       steps in Partner Center, "What's new" and the listing text, ready to paste.
// Nothing is sent to Microsoft: the Store's submission API only takes a Microsoft Entra work account, which this
// project doesn't have, so the kit is uploaded by hand in Partner Center.
Console.OutputEncoding = System.Text.Encoding.UTF8; // "What's new" has bullets
try
{
    var root = Root();
    var version = Props(root);
    var listings = Listings.Load(Path.Combine(root, "store", "listing.json"));
    var whatsNew = Listings.WhatsNew(File.ReadAllText(Path.Combine(root, "CHANGELOG.md")), version);

    switch (args)
    {
        case ["check"]:
            Console.WriteLine($"store/listing.json and \"What's new\" for {version} are within the Store's limits:\n\n{whatsNew}");
            return 0;

        case ["kit", var package, var folder]:
            CheckPackage(package, new Version(version + ".0")); // the Store wants four parts, the last one 0
            Directory.CreateDirectory(folder);
            var name = Path.GetFileName(package);
            if (!Path.GetFullPath(Path.Combine(folder, name)).Equals(Path.GetFullPath(package), StringComparison.OrdinalIgnoreCase))
                File.Copy(package, Path.Combine(folder, name), overwrite: true);
            var text = Kit.Text(version, name, whatsNew, listings);
            File.WriteAllText(Path.Combine(folder, "Store update.txt"), text);
            Console.WriteLine(text);
            return 0;

        default:
            Console.Error.WriteLine("Use: check | kit <package.msix> <folder>");
            return 2;
    }
}
catch (StoreException e)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}

// The package must be the one built for this version, for this Store identity.
static void CheckPackage(string package, Version expected)
{
    if (!File.Exists(package)) throw new StoreException($"{package} doesn't exist.");
    ZipArchive zip;
    try { zip = ZipFile.OpenRead(package); }
    catch (InvalidDataException) { throw new StoreException($"{package} isn't an .msix package."); }
    using var _ = zip;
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

static string Root()
{
    for (var dir = new DirectoryInfo(Environment.CurrentDirectory); dir != null; dir = dir.Parent)
        if (File.Exists(Path.Combine(dir.FullName, "GlassRea.slnx"))) return dir.FullName;
    throw new StoreException("Run this from inside the Glass-Rea repository.");
}

static string Props(string root) =>
    XDocument.Load(Path.Combine(root, "Directory.Build.props")).Descendants("Version").FirstOrDefault()?.Value
        ?? throw new StoreException("Directory.Build.props has no <Version>.");
