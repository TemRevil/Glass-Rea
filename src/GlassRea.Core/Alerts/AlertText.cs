using System.Globalization;
using System.Text.RegularExpressions;
using GlassRea.Core.Protocol;
using GlassRea.Core.Text;

namespace GlassRea.Core.Alerts;

/// <summary>
/// The words of every alert. The title says what happened in a few words; the body says it plainly and, where it
/// helps, what you can do. The same text shows as the Windows notification and on the Alerts page. The service keeps
/// each alert's details (<see cref="AlertInfo.Args"/>) beside its English words, and the app words it again in the
/// chosen language with <see cref="Of(AlertInfo)"/>.
/// </summary>
public static class AlertText
{
    /// <summary>An alert in the chosen language: from its details when it has them, as it was stored otherwise.</summary>
    public static (string Title, string Body) Of(AlertInfo a)
    {
        if ((a.Args ?? Legacy(a)) is { } args)
        {
            try { return Of(a.Kind, args); }
            catch (Exception e) when (e is IndexOutOfRangeException or ArgumentOutOfRangeException or FormatException or OverflowException) { }
        }
        return (a.Title.TrimEnd().EndsWith(':') ? a.Title.TrimEnd() + " a program Windows didn't name" : a.Title, a.Body);
    }

    /// <summary>The words for an alert's kind and details, as each maker below stores them.</summary>
    public static (string Title, string Body) Of(string kind, IReadOnlyList<string> args) => kind switch
    {
        "new_app" => NewApp(args[0], args[1]),
        "new_device" when args[0] == "address" => DeviceNewAddress(DeviceLabel.Words([.. args.Skip(3)]), args[1], args[2]),
        "new_device" => NewDevice(DeviceLabel.Words([.. args.Skip(3)]), args[1], args[2]),
        "device_back" => DeviceBack(DeviceLabel.Words([.. args.Skip(2)]), args[0], long.Parse(args[1], CultureInfo.InvariantCulture)),
        "device_left" => DeviceLeft(DeviceLabel.Words([.. args.Skip(2)]), args[0], long.Parse(args[1], CultureInfo.InvariantCulture)),
        "limit" => Limit(args[0], int.Parse(args[1], CultureInfo.InvariantCulture), long.Parse(args[2], CultureInfo.InvariantCulture),
            long.Parse(args[3], CultureInfo.InvariantCulture), int.Parse(args[4], CultureInfo.InvariantCulture)),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>
    /// The details of an alert stored before 1.2.15, read back from its English words, so it can be worded in the
    /// chosen language too. Null when its words aren't ones this version wrote.
    /// </summary>
    internal static string[]? Legacy(AlertInfo a)
    {
        static Match M(string text, string pattern) => Regex.Match(text, pattern, RegexOptions.CultureInvariant);
        var title = a.Title.Trim();
        var body = a.Body.Trim();
        switch (a.Kind)
        {
            case "new_app":
            {
                var lines = body.Split('\n');
                var name = title == "An unnamed program went online" ? "" : M(title, "^(.+) went online$") is { Success: true } m ? m.Groups[1].Value : null;
                return name is null ? null : [name, lines.Length > 1 ? lines[^1].Trim() : ""];
            }
            case "new_device":
            {
                var at = M(body, @"^(?:Seen for the first time at|Now at) (\S+), hardware address ([^.\s]+)\.");
                if (!at.Success) return null;
                if (M(title, "^(.+) is on a new private address$") is { Success: true } moved) return ["address", at.Groups[1].Value, at.Groups[2].Value, "{0}", moved.Groups[1].Value];
                if (title == "A new device joined your network") return ["new", at.Groups[1].Value, at.Groups[2].Value];
                return M(title, "^(.+) joined your network$") is { Success: true } joined ? ["new", at.Groups[1].Value, at.Groups[2].Value, "{0}", joined.Groups[1].Value] : null;
            }
            case "device_left":
            {
                var who = M(title, "^(.+) left your network$");
                var gone = M(body, @"^Not seen for (.+?)\. It was at (\S+)\.(?: |$)");
                return who.Success && gone.Success && Seconds(gone.Groups[1].Value) is { } s ? [gone.Groups[2].Value, s, "{0}", who.Groups[1].Value] : null;
            }
            case "device_back":
            {
                var who = M(title, "^(.+) is back on your network$");
                var away = M(body, @"^Away for (.+?), now at (\S+?)\.$");
                return who.Success && away.Success && Seconds(away.Groups[1].Value) is { } s ? [away.Groups[2].Value, s, "{0}", who.Groups[1].Value] : null;
            }
            case "limit":
            {
                var reached = M(title, "^(Daily|Monthly) limit reached$");
                var part = M(title, "^(\\d+)% of your (daily|monthly) limit used$");
                var amount = M(body, @"^([\d.]+ [KMGT]?B) of ([\d.]+ [KMGT]?B) used (?:today|this month)\.");
                if (!(reached.Success || part.Success) || !amount.Success || Size(amount.Groups[1].Value) is not { } used || Size(amount.Groups[2].Value) is not { } limit) return null;
                var period = reached.Success ? reached.Groups[1].Value : part.Groups[2].Value;
                var percent = reached.Success ? 100 : int.Parse(part.Groups[1].Value, CultureInfo.InvariantCulture);
                var day = M(body, @"starts again on the (\d+)(?:st|nd|rd|th)") is { Success: true } d ? int.Parse(d.Groups[1].Value, CultureInfo.InvariantCulture) : 1;
                return LimitArgs(char.ToUpperInvariant(period[0]) + period[1..], percent, used, limit, day);
            }
            default:
                return null;
        }

        // "2 hours 5 minutes", as Span wrote it.
        static string? Seconds(string span)
        {
            long total = 0;
            foreach (Match m in Regex.Matches(span, @"(\d+) (day|hour|minute)s?"))
                total += long.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * (m.Groups[2].Value switch { "day" => 86400, "hour" => 3600, _ => 60 });
            return total > 0 ? total.ToString(CultureInfo.InvariantCulture) : null;
        }

        // "8.5 GB", as Bytes.Format wrote it.
        static long? Size(string text)
        {
            var parts = text.Split(' ');
            if (!double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var n)) return null;
            var power = Array.IndexOf(["B", "KB", "MB", "GB", "TB"], parts[1]);
            return power < 0 ? null : (long)Math.Round(n * Math.Pow(1024, power));
        }
    }

    public static string[] NewAppArgs(string? name, string? path) => [name ?? "", path ?? ""];

    /// <param name="moved">It came back on a new private address under the name of one of yours (<see cref="DeviceNewAddress"/>).</param>
    public static string[] NewDeviceArgs(DeviceInfo device, bool moved) => [moved ? "address" : "new", device.Ip, device.Mac, .. DeviceLabel.Parts(device)];

    public static string[] PresenceArgs(DeviceInfo device, string ip, long seconds) =>
        [ip, seconds.ToString(CultureInfo.InvariantCulture), .. DeviceLabel.Parts(device)];

    public static string[] LimitArgs(string period, int percent, long used, long limit, int monthDay) =>
        [period, .. new long[] { percent, used, limit, monthDay }.Select(n => n.ToString(CultureInfo.InvariantCulture))];

    public static (string Title, string Body) NewApp(string? name, string? path)
    {
        var title = string.IsNullOrWhiteSpace(name) ? L.T("An unnamed program went online") : L.F("{0} went online", name.Trim());
        var body = L.T("This is the first time it has connected to the internet. If you don't recognise it, you can block it on the Firewall page.");
        return (title, string.IsNullOrWhiteSpace(path) ? body : $"{body}\n{path}");
    }

    public static (string Title, string Body) NewDevice(string? name, string ip, string mac) => (
        string.IsNullOrWhiteSpace(name) ? L.T("A new device joined your network") : L.F("{0} joined your network", name.Trim()),
        L.F("Seen for the first time at {0}, hardware address {1}. If it isn't yours, someone else may be using your network.", ip, mac));

    /// <summary>
    /// A device that came back on a new private address under the name of one of yours, and was taken for it. Anyone
    /// can name a device that way, so it's reported like a new device rather than merged in silence.
    /// </summary>
    public static (string Title, string Body) DeviceNewAddress(string name, string ip, string mac) => (
        L.F("{0} is on a new private address", name.Trim()),
        L.F("Now at {0}, hardware address {1}. Phones change their private address now and then, so it's shown as the same device. If it isn't yours, Forget it on the Devices page; someone else may be using your network.", ip, mac));

    public static (string Title, string Body) DeviceLeft(string name, string ip, long goneSeconds) => (
        L.F("{0} left your network", name.Trim()),
        L.F("Not seen for {0}. It was at {1}. You'll be told when it comes back.", Span(goneSeconds), ip));

    public static (string Title, string Body) DeviceBack(string name, string ip, long awaySeconds) => (
        L.F("{0} is back on your network", name.Trim()),
        L.F("Away for {0}, now at {1}.", Span(awaySeconds), ip));

    /// <summary>A length of time in words, to the minute under a day and to the hour above: "1 hour 5 minutes", "2 days 3 hours".</summary>
    public static string Span(long seconds)
    {
        static string Minutes(long n) => n == 1 ? L.T("1 minute") : L.F("{0} minutes", n);
        static string Hours(long n) => n == 1 ? L.T("1 hour") : L.F("{0} hours", n);
        static string Days(long n) => n == 1 ? L.T("1 day") : L.F("{0} days", n);
        var minutes = Math.Max(1, seconds / 60);
        if (minutes < 60) return Minutes(minutes);
        var hours = minutes / 60;
        if (hours < 24) return minutes % 60 == 0 ? Hours(hours) : $"{Hours(hours)} {Minutes(minutes % 60)}";
        return hours % 24 == 0 ? Days(hours / 24) : $"{Days(hours / 24)} {Hours(hours % 24)}";
    }

    /// <param name="period">"Daily" or "Monthly".</param>
    /// <param name="monthDay">The day of the month the monthly count starts again (Settings > Data).</param>
    public static (string Title, string Body) Limit(string period, int percent, long used, long limit, int monthDay = 1)
    {
        var monthly = period.Equals("Monthly", StringComparison.OrdinalIgnoreCase);
        var restart = !monthly ? L.T("The count starts again at midnight.")
            : monthDay > 28 ? L.F("The count starts again on the {0}, or the last day of a shorter month.", L.Ordinal(monthDay))
            : L.F("The count starts again on the {0}.", L.Ordinal(monthDay));
        var amount = monthly
            ? L.F("{0} of {1} used this month.", Bytes.Format(used), Bytes.Format(limit))
            : L.F("{0} of {1} used today.", Bytes.Format(used), Bytes.Format(limit));
        return percent >= 100
            ? (L.T(monthly ? "Monthly limit reached" : "Daily limit reached"), L.Sentences(amount, L.T("Glass-Rea doesn't cut your connection."), restart))
            : (L.F(monthly ? "{0}% of your monthly limit used" : "{0}% of your daily limit used", percent), L.Sentences(amount, restart));
    }
}
