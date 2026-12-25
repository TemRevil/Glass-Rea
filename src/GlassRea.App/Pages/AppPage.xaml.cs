using GlassRea.App.Controls;
using GlassRea.App.Support;
using GlassRea.Core.Look;
using GlassRea.Core.Net;
using GlassRea.Core.Protocol;
using GlassRea.Core.Usage;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using GlassRea.Core.Text;

namespace GlassRea.App.Pages;

public sealed record HostRow(string Name, string Ip, string Down, string Up, string Seen);

/// <summary>One app, opened from Apps: what it moved in the period, who it talked to, and a way to block it.</summary>
public sealed partial class AppPage : UserControl, IPage
{
    private static long _pendingId;
    private static PeriodPicker? _pendingPeriod;

    private readonly PeriodPicker _period = new(Periods.Kind.Month);
    private readonly LiveList<HostItem, HostRow> _hosts = new(h => h.Ip);
    private long _selected;
    /// <summary>Every row (all time) the app is made of, for blocking.</summary>
    private List<AppUsage> _rows = [];
    private string _name = "";

    /// <summary>Opens <paramref name="appId"/> next, over the same period as <paramref name="period"/>.</summary>
    public static void Open(long appId, PeriodPicker period)
    {
        _pendingId = appId;
        _pendingPeriod = period;
    }

    public AppPage()
    {
        InitializeComponent();
        Hosts.ItemsSource = _hosts;
        PickerHost.Content = _period;
        _period.Changed += () => _ = Refresh();
        Networks.Changed += () => { if (IsLoaded) _ = Refresh(); };
    }

    public TimeSpan RefreshEvery => TimeSpan.FromSeconds(15);

    public async Task Refresh() => await Show(fresh: false);

    private async Task Show(bool fresh)
    {
        var changed = false;
        if (_pendingId != 0)
        {
            changed = _pendingId != _selected;
            _selected = _pendingId;
            _pendingId = 0;
            if (_pendingPeriod is { } p) _period.Match(p);
            _pendingPeriod = null;
        }
        var to = Math.Min(_period.To, DateTimeOffset.Now.ToUnixTimeSeconds() + 1);
        var network = Networks.Selected;
        var report = await Service.Call<UsageReport>("usage", _period.From, to, network: network);
        var all = await AllApps.Get(fresh);
        await AppFaces.Prepare(report.Apps.Concat(all.Apps));

        // The app as a whole (every version, every sign-in's copy), and what of it the period has.
        if (AppFaces.Merge(all.Apps).FirstOrDefault(g => g.Ids.Contains(_selected)) is not { } whole) return;
        var key = AppFaces.Key(whole.App);
        var inPeriod = AppFaces.Merge(report.Apps).FirstOrDefault(g => AppFaces.Key(g.App) == key);
        var app = inPeriod?.App ?? whole.App with { NetIn = 0, NetOut = 0, LanIn = 0, LanOut = 0 };
        _rows = [.. all.Apps.Where(a => whole.Ids.Contains(a.AppId))];

        var face = AppFaces.For(whole.App);
        _name = face.Name;
        AppIcon.Glyph = face.Glyph;
        AppIcon.Icon = face.Icon;
        AppTitle.Text = face.Name;
        AppTagText.Text = face.Tag;
        AppTag.Visibility = face.Tag.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        AppSub.Text = _period.Label + Networks.On;
        ToolTipService.SetToolTip(AppTitle, face.About);
        KDown.Text = Fmt.Bytes(app.NetIn);
        KUp.Text = Fmt.Bytes(app.NetOut);
        // A VPN carries the other apps' traffic, so it isn't in the apps' total; its share is of the connection.
        var total = app.IsTunnel ? report.ConnectionIn + report.ConnectionOut : report.NetIn + report.NetOut;
        KShareLabel.Text = L.T(app.IsTunnel ? "Share of your connection" : "Share of the period");
        KShare.Text = total > 0 ? Fmt.Percent(Math.Min(1, (double)(app.NetIn + app.NetOut) / total)) : app.IsTunnel ? "-" : L.Percent(0);

        var (canBlock, blocked) = AppBlocks.State(_rows);
        BlockButton.Content = L.T(blocked ? "Allow internet" : "Block internet");
        BlockButton.IsEnabled = canBlock && !PermissionState.IsOff(Feature.Blocking);
        ToolTipService.SetToolTip(BlockButton, canBlock ? null : L.T("This one has no program file of its own, so it can't be blocked separately."));
        if (changed) foreach (var child in Detail.Children) Motion.Arrive(child, 0, rise: 6);

        // Every row of the app in the period, as one list of hosts.
        var hosts = new List<HostUsage>();
        var shownTo = Math.Min(_period.To, DateTimeOffset.Now.ToUnixTimeSeconds());
        foreach (var id in inPeriod?.Ids ?? []) hosts.AddRange(await Service.Call<List<HostUsage>>("hosts", _period.From, shownTo, appId: id, network: network));
        hosts = hosts.GroupBy(h => h.Ip).Select(g => new HostUsage(g.Key, g.Select(h => h.Name).FirstOrDefault(n => n is not null),
            g.Sum(h => h.In), g.Sum(h => h.Out), g.Max(h => h.LastSeen))).OrderByDescending(h => h.In + h.Out).ToList();
        Scope ScopeOf(HostUsage h) => System.Net.IPAddress.TryParse(h.Ip, out var ip) ? AddressScope.Classify(ip) : Scope.Internet;
        // Devices on the network are named as the Devices page names them.
        var lan = hosts.Any(h => h.Name is null && ScopeOf(h) == Scope.Lan)
            ? (await Service.Call<List<DeviceInfo>>("devices")).GroupBy(d => d.Ip).ToDictionary(g => g.Key, g => DeviceLabel.For(g.MaxBy(d => d.LastSeen)!))
            : [];
        if (changed) _hosts.Sync([]); // another app's hosts: start the list afresh rather than morph it
        _hosts.Sync(hosts.Select(h =>
        {
            var name = h.Name ?? (ScopeOf(h) == Scope.Lan ? lan.GetValueOrDefault(h.Ip) ?? L.T("Device on your network") : h.Ip);
            return new HostRow(name, h.Ip, Fmt.Bytes(h.In), Fmt.Bytes(h.Out), Fmt.Ago(h.LastSeen));
        }).ToList());
        NoHosts.Visibility = hosts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnBack(object sender, RoutedEventArgs e) => MainWindow.Instance?.Navigate("apps");

    private async void OnBlock(object sender, RoutedEventArgs e)
    {
        var block = !AppBlocks.State(_rows).Blocked;
        BlockButton.IsEnabled = false;
        try
        {
            foreach (var id in AppBlocks.ToChange(_rows, block)) await Service.Do("block", id, block);
            BlockError.IsOpen = false;
        }
        catch (Exception ex)
        {
            BlockError.Title = L.F(block ? "Couldn't block {0}" : "Couldn't allow {0}", _name);
            BlockError.Message = ex.Message;
            BlockError.IsOpen = true;
        }
        await Show(fresh: true);
    }
}
