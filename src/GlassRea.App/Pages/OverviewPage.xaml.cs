using System.Globalization;
using GlassRea.App.Controls;
using GlassRea.App.Support;
using GlassRea.Core.Look;
using GlassRea.Core.Protocol;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using GlassRea.Core.Text;
using GlassRea.Core.Alerts;

namespace GlassRea.App.Pages;

/// <summary>Answers "where did my data go" first: one sentence, the chart, the top apps, then now / month / alerts.</summary>
public sealed partial class OverviewPage : UserControl, IPage
{
    private readonly LiveList<AppItem, AppRow> _topApps = new(r => r.Id);
    private readonly PeriodPicker _period = new(Periods.Kind.Day);
    private string _shownKey = "";
    private bool _counted;

    public OverviewPage()
    {
        InitializeComponent();
        PickerHost.Content = _period;
        _period.Changed += () => _ = Refresh();
        Networks.Changed += () => { if (IsLoaded) _ = Refresh(); };
    }

    public TimeSpan RefreshEvery => TimeSpan.FromSeconds(10);

    public async Task Refresh()
    {
        var from = _period.From;
        var to = Math.Min(_period.To, DateTimeOffset.Now.ToUnixTimeSeconds() + 1);
        var network = Networks.Selected;
        var r = await Service.Call<UsageReport>("usage", from, to, network: network);
        var total = r.NetIn + r.NetOut;
        var phrase = Phrase() + Networks.On;
        PeriodText.Text = _period.Label;

        var appRows = await AppRow.From(r);
        var top = AppFaces.Merge(r.Apps).Select(m => m.App).Where(a => !a.IsTunnel).MaxBy(a => a.NetIn + a.NetOut);
        if (total == 0)
        {
            HeadA.Text = L.F("Nothing has used the internet {0} yet.", phrase);
            HeadTotal.Text = HeadB.Text = "";
        }
        else
        {
            // The amount is its own run, so the sentence is split where it goes: "You used | 3 GB | today."
            var sentence = L.T("You used {0} {1}.");
            var at = Math.Max(0, sentence.IndexOf("{0}", StringComparison.Ordinal));
            HeadA.Text = string.Format(CultureInfo.InvariantCulture, sentence[..at], "", phrase);
            HeadB.Text = L.Sentences(string.Format(CultureInfo.InvariantCulture, sentence[(at + 3)..], "", phrase),
                top is null ? "" : L.F("{0} took {1} of it.", AppFaces.For(top).Name, Fmt.Percent((double)(top.NetIn + top.NetOut) / total)));
            if (!_counted) { _counted = true; Motion.CountUp(DispatcherQueue, total, Fmt.Bytes, s => HeadTotal.Text = s); }
            else HeadTotal.Text = Fmt.Bytes(total);
        }

        var key = $"{_period.Kind}:{from}:{network}";
        Chart.SetBars(Bars.For(r, _period.Kind, _period.From, _period.To), animate: key != _shownKey);
        _shownKey = key;
        DownText.Text = L.F("Download {0}", Fmt.Bytes(r.NetIn));
        UpText.Text = L.F("Upload {0}", Fmt.Bytes(r.NetOut));
        var tunnel = r.Apps.FirstOrDefault(a => a.IsTunnel && a.NetIn + a.NetOut > 0);
        TunnelText.Text = TunnelLine(r, tunnel);
        if (r.ImportedBefore > from)
        {
            HistoryNote.Text = L.F("Before {0} the figures come from the usage history Windows keeps, which records whole hours and counts local network traffic as internet.", Fmt.DateTime(r.ImportedBefore));
            HistoryNote.Visibility = Visibility.Visible;
        }
        else HistoryNote.Visibility = Visibility.Collapsed;

        TopTitle.Text = L.T(!IsCurrent() ? "Top apps" : _period.Kind switch { Periods.Kind.Day => "Top apps today", Periods.Kind.Week => "Top apps this week", _ => "Top apps this month" });
        var rows = appRows.Take(7).ToList();
        TopApps.ItemsSource ??= _topApps;
        _topApps.Sync(rows);
        NoApps.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        ShowNow();
        await ShowMonth(r, network);
        await ShowAlerts();
    }

    private bool IsCurrent() => _period.From <= DateTimeOffset.Now.ToUnixTimeSeconds() && DateTimeOffset.Now.ToUnixTimeSeconds() < _period.To;

    private string Phrase()
    {
        var start = DateTimeOffset.FromUnixTimeSeconds(_period.From).ToLocalTime();
        if (IsCurrent()) return L.T(_period.Kind switch { Periods.Kind.Day => "today", Periods.Kind.Week => "this week", _ => "this month" });
        return _period.Kind switch
        {
            Periods.Kind.Day => L.F("on {0}", L.Date(start, "dddd d MMM")),
            Periods.Kind.Week => L.F("in the week of {0}", L.Date(start, "d MMM")),
            _ => L.F("in {0}", L.Date(start, "MMMM yyyy")),
        };
    }

    private void ShowNow()
    {
        var live = MainWindow.Live;
        var busy = live?.Top.Where(a => a.InPerSec + a.OutPerSec > 0).ToList() ?? [];
        if (busy.Count == 0)
        {
            NowText.Text = L.T("Nothing is using the internet right now.");
            NowMore.Text = "";
            return;
        }
        var first = busy[0];
        NowText.Text = first.InPerSec >= first.OutPerSec
            ? L.F("{0} is downloading at {1}.", first.Name, Fmt.Rate(first.InPerSec))
            : L.F("{0} is uploading at {1}.", first.Name, Fmt.Rate(first.OutPerSec));
        NowMore.Text = busy.Count > 1 ? L.F("Also active: {0}", string.Join(", ", busy.Skip(1).Take(3).Select(a => a.Name))) : "";
    }

    /// <summary>
    /// With a VPN on, what crossed the connection (what the internet provider counts, and what limits use) is more than
    /// what the apps moved: the VPN's headers and encryption ride along.
    /// </summary>
    private static string TunnelLine(UsageReport r, AppUsage? tunnel)
    {
        if (tunnel is null) return "";
        var connection = r.ConnectionIn + r.ConnectionOut;
        var extra = connection - (r.NetIn + r.NetOut);
        return extra > 0
            ? L.F("Your connection carried {0}, {1} of it {2}'s overhead", Fmt.Bytes(connection), Fmt.Bytes(extra), tunnel.Name)
            : L.F("{0} tunnel {1}, not counted twice", tunnel.Name, Fmt.Bytes(r.TunnelIn + r.TunnelOut));
    }

    /// <summary>This month on every network, whichever one the page shows: that's what the monthly limit counts.</summary>
    private async Task ShowMonth(UsageReport current, long? network)
    {
        var (from, to, _) = Periods.Range(Periods.Kind.Month, DateTime.Today);
        var month = network is null && _period.Kind == Periods.Kind.Month && _period.From == from
            ? current
            : await Service.Call<UsageReport>("usage", from, DateTimeOffset.Now.ToUnixTimeSeconds() + 1);
        var used = month.NetIn + month.NetOut;
        MonthText.Text = Fmt.Bytes(used);
        var settings = await Service.Call<Dictionary<string, string>>("settings");
        long.TryParse(settings.GetValueOrDefault(SettingKeys.MonthlyLimit), out var limit);
        var daysLeft = (int)Math.Ceiling((DateTimeOffset.FromUnixTimeSeconds(to) - DateTimeOffset.Now).TotalDays);
        if (limit > 0)
        {
            LimitText.Text = L.F("limit {0}", Fmt.Bytes(limit));
            MonthBar.Visibility = Visibility.Visible;
            MonthBar.Value = Math.Min(1, (double)used / limit);
            LeftText.Text = used < limit
                ? L.F("{0} left, {1}", Fmt.Bytes(limit - used), ToGo(daysLeft))
                : L.F("Over by {0}", Fmt.Bytes(used - limit));
            MonthNote.Text = L.T(network is null ? "You'll be told at 80% and 100%." : "All networks together, as the limit counts. You'll be told at 80% and 100%.");
        }
        else
        {
            LimitText.Text = "";
            LeftText.Text = ToGo(daysLeft);
            MonthBar.Visibility = Visibility.Collapsed;
            MonthNote.Text = L.T(network is null ? "No monthly limit. Set one in Settings to get a warning before you run out."
                : "All networks together. No monthly limit. Set one in Settings to get a warning before you run out.");
        }
    }

    private static string ToGo(int days) => days == 1 ? L.T("1 day to go") : L.F("{0} days to go", days);

    private async Task ShowAlerts()
    {
        var alerts = await Service.Call<List<AlertInfo>>("alerts", afterId: 0);
        AlertList.Children.Clear();
        foreach (var a in alerts.OrderByDescending(a => a.Time).Take(2))
        {
            var row = new Grid { ColumnSpacing = 10 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.Children.Add(new FontIcon { Glyph = AlertsPage.Glyph(a.Kind), FontSize = 14, Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["AccentBrush"], VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0) });
            var text = new StackPanel { Spacing = 1 };
            text.Children.Add(new TextBlock { Text = AlertText.Of(a).Title, TextWrapping = TextWrapping.Wrap });
            text.Children.Add(new TextBlock { Text = Fmt.Ago(a.Time), Style = (Style)Application.Current.Resources["Caption"] });
            Grid.SetColumn(text, 1);
            row.Children.Add(text);
            AlertList.Children.Add(row);
        }
        NoAlerts.Visibility = alerts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnSeeAll(object sender, RoutedEventArgs e) => MainWindow.Instance?.Navigate("apps");
}
