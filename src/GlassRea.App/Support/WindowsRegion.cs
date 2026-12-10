using System.Runtime.InteropServices;

namespace GlassRea.App.Support;

/// <summary>
/// Windows' "Country or region" (Settings > Time and language > Language and region), as two letters, read in the
/// app because the service runs as SYSTEM and sees another account's. Never looked up online.
/// </summary>
public static partial class WindowsRegion
{
    public static unsafe string? Current()
    {
        var name = stackalloc char[16];
        var length = GetUserDefaultGeoName(name, 16);
        return length > 1 ? new string(name, 0, length - 1) : null; // the count includes the ending null
    }

    [LibraryImport("kernel32.dll")]
    private static unsafe partial int GetUserDefaultGeoName(char* geoName, int geoNameCount);
}
