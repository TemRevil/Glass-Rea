namespace GlassRea.Core.Usage;

/// <summary>One row in the app list. Key is stable across runs: lower-case path, plus "|service" for svchost services.</summary>
public sealed record AppIdentity(string Key, string Name, string? Path, string? Service, bool IsTunnel)
{
    public static readonly AppIdentity System = new("system", "System", null, null, false);
    public static readonly AppIdentity Unknown = new("unknown", "Unknown (ended before it could be identified)", null, null, false);

    public static string KeyFor(string path, string? service) =>
        service is null ? path.ToLowerInvariant() : $"{path.ToLowerInvariant()}|{service.ToLowerInvariant()}";
}

/// <summary>
/// VPN and proxy programs whose own traffic is the copy of other apps' traffic: a VPN's encrypted tunnel, or a proxy
/// tool's connection out for the apps that go through it. Counting both would double the total, so their rows are
/// shown apart and left out of totals. The known ones are always matched, wherever the PC is (one that isn't installed
/// costs nothing); Settings lists the ones known in the PC's region (<see cref="Shown"/>), and the setting holds only
/// the person's own additions.
/// </summary>
public static class TunnelProcesses
{
    /// <summary>A known tool, by the name people know it by and its program files (a <c>*</c> stands for any part).</summary>
    public sealed record Known(string Name, string[] Files, bool AsiaOnly = false);

    public static readonly Known[] Builtin =
    [
        new("Cloudflare WARP", ["warp-svc.exe"]),
        new("WireGuard", ["wireguard.exe"]),
        new("OpenVPN", ["openvpn.exe"]),
        new("Proton VPN", ["ProtonVPN.WireGuardService.exe"]),
        new("NordVPN", ["nordvpn-service.exe"]),
        new("V2Ray", ["v2ray.exe", "wv2ray.exe"]),
        new("Xray", ["xray.exe"]),
        new("sing-box", ["sing-box.exe"]),
        // Clash's core today, inside Clash Verge, FlClash, v2rayN and others. Its apps name and version the file
        // differently, but never as broadly as "*mihomo*", which would also take the Mihomo Party app itself.
        new("mihomo (Clash Verge, Clash Party)", ["mihomo.exe", "mihomo-alpha.exe", "mihomo-windows-*.exe", "verge-mihomo*.exe"], AsiaOnly: true),
        new("FlClash", ["FlClashCore.exe"], AsiaOnly: true),
    ];

    /// <summary>Every known program file, as matched.</summary>
    public static readonly string[] Defaults = [.. Builtin.SelectMany(k => k.Files)];

    /// <summary>The known tools to list on a PC whose Windows region is <paramref name="region"/> (two letters).</summary>
    public static IEnumerable<Known> Shown(string? region) => Builtin.Where(k => !k.AsiaOnly || Regions.InAsia(region));

    /// <summary>
    /// The person's own entries from the stored setting: usable ones, without the known ones (before 1.2.15 the
    /// setting held the known list too).
    /// </summary>
    public static string[] Own(string? stored) =>
    [
        .. (stored ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(n => Usable(n) && !Defaults.Contains(n, StringComparer.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase),
    ];

    /// <summary>What's matched: the known programs and the person's own.</summary>
    public static string[] Names(string? stored) => [.. Defaults, .. Own(stored)];

    /// <summary>
    /// A file name, or one with <c>*</c> for any part. A pattern must keep at least 3 letters or digits of its own
    /// (".exe" not counted), so "*", "*.exe" or "*a*" can't take every app out of the totals.
    /// </summary>
    public static bool Usable(string entry)
    {
        if (string.IsNullOrWhiteSpace(entry) || entry.IndexOfAny(['\\', '/', ':', '?', '"', '<', '>', '|']) >= 0) return false;
        if (!entry.Contains('*')) return true;
        var own = entry.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? entry[..^4] : entry;
        return own.Count(char.IsLetterOrDigit) >= 3;
    }

    public static bool Matches(string fileName, string entry)
    {
        if (!Usable(entry)) return false;
        if (!entry.Contains('*')) return string.Equals(fileName, entry, StringComparison.OrdinalIgnoreCase);
        var pattern = "^" + string.Join(".*", entry.Split('*').Select(System.Text.RegularExpressions.Regex.Escape)) + "$";
        return System.Text.RegularExpressions.Regex.IsMatch(fileName, pattern,
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    }

    public static bool IsTunnel(string? path, IEnumerable<string> names) =>
        path is not null && System.IO.Path.GetFileName(path) is { Length: > 0 } file && names.Any(n => Matches(file, n));
}
