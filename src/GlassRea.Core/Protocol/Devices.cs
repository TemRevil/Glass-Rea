using GlassRea.Core.Text;

namespace GlassRea.Core.Protocol;

/// <summary>What kind of thing a device is, as the scanner judged it. Stored and sent as these strings.</summary>
public static class DeviceKinds
{
    public const string Router = "router";
    public const string Computer = "computer";
    public const string Phone = "phone";
    public const string Tablet = "tablet";
    public const string Tv = "tv";
    public const string Speaker = "speaker";
    public const string Printer = "printer";
    public const string Console = "console";
    public const string Camera = "camera";
    public const string Watch = "watch";
    public const string SmartHome = "smart_home";
    public const string Storage = "storage";
    public const string Network = "network";
    public const string Unknown = "unknown";

    /// <summary>
    /// A kind on its own ("Phone") and after its maker or system ("Samsung phone", "Android phone"), as English
    /// templates looked up in the chosen language (Core/Text/L.cs). Null for an unknown kind.
    /// </summary>
    public static (string Alone, string After)? Words(string? kind) => kind switch
    {
        Router => ("Router", "{0} router"),
        Computer => ("Computer", "{0} computer"),
        Phone => ("Phone", "{0} phone"),
        Tablet => ("Tablet", "{0} tablet"),
        Tv => ("TV", "{0} TV"),
        Speaker => ("Speaker", "{0} speaker"),
        Printer => ("Printer", "{0} printer"),
        Console => ("Game console", "{0} game console"),
        Camera => ("Camera", "{0} camera"),
        Watch => ("Watch", "{0} watch"),
        SmartHome => ("Smart home device", "{0} smart home device"),
        Storage => ("Network storage", "{0} network storage"),
        Network => ("Network device", "{0} network device"),
        _ => null,
    };
}

/// <summary>Operating systems the scanner can tell apart.</summary>
public static class DeviceOs
{
    public const string Ios = "ios";
    public const string IpadOs = "ipados";
    public const string MacOs = "macos";
    public const string TvOs = "tvos";
    public const string WatchOs = "watchos";
    public const string Android = "android";
    public const string Windows = "windows";
    public const string Linux = "linux";

    public static string? Display(string? os) => os switch
    {
        Ios => "iOS",
        IpadOs => "iPadOS",
        MacOs => "macOS",
        TvOs => "tvOS",
        WatchOs => "watchOS",
        Android => "Android",
        Windows => "Windows",
        Linux => "Linux",
        _ => null,
    };
}

public static class DeviceLabel
{
    /// <summary>
    /// What to call a device: the name it gives itself, or else what it is ("iPhone", "Samsung phone", "Apple device"),
    /// or, for a device hiding behind a private address with nothing else to go on, "Private device".
    /// </summary>
    public static string For(DeviceInfo d) => Words(Parts(d));

    /// <summary>
    /// <see cref="For"/> as an English template and its values, so an alert can keep it and the app word it in the
    /// chosen language later: ["{0}", "Omars-iPhone"], ["{0} phone", "Samsung"], ["Private device"].
    /// </summary>
    public static string[] Parts(DeviceInfo d)
    {
        if (!string.IsNullOrWhiteSpace(d.CustomName)) return ["{0}", d.CustomName.Trim()];
        if (!string.IsNullOrWhiteSpace(d.Name)) return ["{0}", d.Name.Trim()];
        return WhatParts(d) ?? [d.Randomized ? "Private device" : "Unnamed device"];
    }

    /// <summary>Parts made by <see cref="Parts"/>, in the chosen language. A template the app doesn't know shows as its values.</summary>
    public static string Words(IReadOnlyList<string> parts) =>
        parts.Count == 0 ? "" : parts.Count == 1 ? L.T(parts[0]) : L.F(parts[0], [.. parts.Skip(1)]);

    public const int MaxNameLength = 40;

    /// <summary>
    /// Checks a name typed on the Devices page: trimmed, Arabic-Indic and Persian digits made 0-9, at most
    /// <see cref="MaxNameLength"/> characters, no control characters. Blank means "go back to its own name" (null).
    /// </summary>
    public static bool TryCleanName(string? name, out string? clean)
    {
        clean = null;
        if (string.IsNullOrWhiteSpace(name)) return true;
        var text = new string(name.Trim().Select(ch => ch switch
        {
            >= '\u0660' and <= '\u0669' => (char)('0' + ch - '\u0660'),
            >= '\u06F0' and <= '\u06F9' => (char)('0' + ch - '\u06F0'),
            _ => ch,
        }).ToArray());
        if (text.Length > MaxNameLength || text.Any(char.IsControl)) return false;
        clean = text;
        return true;
    }

    /// <summary>What the device is, without its name: "iPhone", "Samsung phone", "Greenpacket router". Null when unknown.</summary>
    public static string? What(DeviceInfo d) => WhatParts(d) is { } parts ? Words(parts) : null;

    private static string[]? WhatParts(DeviceInfo d)
    {
        if (d.IsGateway) return d.Vendor is null ? ["Router"] : ["{0} router", d.Vendor];
        if (!string.IsNullOrWhiteSpace(d.Model)) return ["{0}", d.Model.Trim()];
        var apple = d.Os switch
        {
            DeviceOs.Ios => "iPhone",
            DeviceOs.IpadOs => "iPad",
            DeviceOs.MacOs => "Mac",
            DeviceOs.TvOs => "Apple TV",
            DeviceOs.WatchOs => "Apple Watch",
            _ => null,
        };
        if (apple is not null) return ["{0}", apple];
        var words = DeviceKinds.Words(d.Kind);
        if (d.Vendor is not null) return [words?.After ?? "{0} device", d.Vendor];
        if (d.Os is DeviceOs.Windows && d.Kind is DeviceKinds.Computer) return ["Windows PC"];
        if (words is { } w && DeviceOs.Display(d.Os) is { } os) return [w.After, os];
        if (words is { } alone) return [alone.Alone];
        return null;
    }

}
