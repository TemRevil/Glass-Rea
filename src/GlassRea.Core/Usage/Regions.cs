namespace GlassRea.Core.Usage;

/// <summary>Windows' "Country or region" setting, as two letters, grouped as the UN groups countries (M49).</summary>
public static class Regions
{
    private static readonly HashSet<string> Asia = new(StringComparer.OrdinalIgnoreCase)
    {
        "KZ", "KG", "TJ", "TM", "UZ", // Central
        "CN", "HK", "MO", "KP", "JP", "MN", "KR", "TW", // Eastern
        "BN", "KH", "ID", "LA", "MY", "MM", "PH", "SG", "TH", "TL", "VN", // South-eastern
        "AF", "BD", "BT", "IN", "IR", "MV", "NP", "PK", "LK", // Southern
        "AM", "AZ", "BH", "CY", "GE", "IQ", "IL", "JO", "KW", "LB", "OM", "QA", "SA", "PS", "SY", "TR", "AE", "YE", // Western
    };

    public static bool InAsia(string? region) => region is not null && Asia.Contains(region);
}
