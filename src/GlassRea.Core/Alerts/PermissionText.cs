using GlassRea.Core.Protocol;
using GlassRea.Core.Text;

namespace GlassRea.Core.Alerts;

/// <summary>
/// The words of the permission screen, the Permissions card in Settings and the bar a page shows while its feature is
/// off. Each says what the feature does and why it needs the service's system rights.
/// </summary>
public static class PermissionText
{
    public static string Title(Feature f) => f switch
    {
        Feature.Usage => L.T("Usage per app"),
        Feature.Blocking => L.T("Blocking apps"),
        Feature.History => L.T("Past usage from Windows"),
        Feature.Devices => L.T("Device discovery"),
        _ => throw new ArgumentOutOfRangeException(nameof(f)),
    };

    public static string Why(Feature f) => f switch
    {
        Feature.Usage => L.T("Counts each app's internet use from Windows' network events. Only Windows itself can read those, so the service runs as SYSTEM."),
        Feature.Blocking => L.T("Lets Block internet stop an app in Windows' firewall. Only an administrator or SYSTEM can add firewall filters."),
        Feature.History => L.T("Reads once what Windows recorded before Glass-Rea was installed. Windows keeps that file where only SYSTEM can open it."),
        Feature.Devices => L.T("Finds the phones, TVs and computers on your network and listens for their names. This adds a firewall rule for your private networks only."),
        _ => throw new ArgumentOutOfRangeException(nameof(f)),
    };

    public static string OffTitle(Feature f) => L.F("{0} is off", Title(f));

    public static string OffBody(Feature f) => f switch
    {
        Feature.Usage => L.T("Nothing is being counted. Turn it on to see what each app uses."),
        Feature.Blocking => L.T("Apps can't be blocked. Turn it on to use Block internet."),
        Feature.History => L.T("Windows' past usage isn't read."),
        Feature.Devices => L.T("Your network isn't scanned. Turn it on to see its devices."),
        _ => throw new ArgumentOutOfRangeException(nameof(f)),
    };
}
