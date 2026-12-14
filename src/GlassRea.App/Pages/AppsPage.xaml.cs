using GlassRea.App.Controls;
using GlassRea.App.Support;
using GlassRea.Core.Look;
using GlassRea.Core.Protocol;
using GlassRea.Core.Usage;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using GlassRea.Core.Text;

namespace GlassRea.App.Pages;

/// <summary>
/// Every app with its download, upload and total for the period, and a switch that blocks its internet. Blocked apps
/// stay in the list whatever the period, and the search finds every app ever seen. Clicking one opens its own page.
/// </summary>
public sealed partial class AppsPage : UserControl, IPage
{
    private readonly PeriodPicker _period = new(Periods.Kind.Month);
    private readonly LiveList<AppItem, AppRow> _rows = new(r => r.Id);
    /// <summary>Every row (all time) each listed app is made of, for its switch.</summary>
    private Dictionary<long, List<AppUsage>> _rowsOf = [];
    private string _shown = "";
    private bool _busy, _fresh;

    public AppsPage()
    {
        InitializeComponent();
        List.ItemsSource = _rows;
        PickerHost.Content = _period;
        _period.Changed += () => _ = Refresh();
        Networks.Changed += () => { if (IsLoaded) _ = Refresh(); };
        KindsTip.Text = string.Join("\n\n", AppFaces.Kinds.Select(k => $"{k.Title}\n{k.Text}"));
    }

    public TimeSpan RefreshEvery => TimeSpan.FromSeconds(10);

    public async Task Refresh()
    {
        if (_busy) return;
        var to = Math.Min(_period.To, DateTimeOffset.Now.ToUnixTimeSeconds() + 1);
        var network = Networks.Selected;
        var r = await Service.Call<UsageReport>("usage", _period.From, to, network: network);
        var all = await AllApps.Get(_fresh);
        _fresh = false;
        await AppFaces.Prepare(r.Apps.Concat(all.Apps));
        PeriodText.Text = _period.Label + Networks.On;
        TotalText.Text = Fmt.Bytes(r.NetIn + r.NetOut);
        DownText.Text = Fmt.Bytes(r.NetIn);
        UpText.Text = Fmt.Bytes(r.NetOut);

        var byId = all.Apps.ToDictionary(a => a.AppId);
        var everyRow = AppFaces.Merge(all.Apps).ToDictionary(g => AppFaces.Key(g.App), g => g);
        var q = Search.Text.Trim();
        bool Matches(AppUsage a) => q.Length == 0 || AppFaces.For(a) is var f && (f.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase) || f.About.Contains(q, StringComparison.CurrentCultureIgnoreCase));

        // The period's apps, then blocked apps it doesn't have, then (while searching) every other app ever seen.
        var used = AppFaces.Merge(r.Apps).Where(m => m.App.NetIn + m.App.NetOut > 0).Select(m => m.App).ToList();
        var keys = used.Select(AppFaces.Key).ToHashSet();
        var idle = everyRow.Where(e => !keys.Contains(e.Key)
                && (q.Length > 0 || e.Value.Ids.Any(id => byId.TryGetValue(id, out var a) && a.Blocked)))
            .Select(e => e.Value.App with { NetIn = 0, NetOut = 0, LanIn = 0, LanOut = 0 });
        var apps = used.Concat(idle).Where(Matches).ToList();
        var max = Math.Max(1, used.Where(a => !a.IsTunnel).Select(a => a.NetIn + a.NetOut).DefaultIfEmpty(1).Max());

        _rowsOf = apps.ToDictionary(a => a.AppId, a => everyRow.TryGetValue(AppFaces.Key(a), out var g)
            ? g.Ids.Select(id => byId[id]).ToList()
            : [a]);
        var rows = apps
            .OrderBy(a => a.NetIn + a.NetOut == 0).ThenBy(a => a.IsTunnel).ThenByDescending(a => a.NetIn + a.NetOut)
            .Select(a =>
            {
                var face = AppFaces.For(a);
                var sub = a.LanIn + a.LanOut > 0 && !a.IsTunnel ? L.F("{0}, plus {1} on the local network", face.About, Fmt.Bytes(a.LanIn + a.LanOut)) : face.About;
                var (canBlock, blocked) = AppBlocks.State(_rowsOf[a.AppId]);
                return new AppRow(a.AppId, face.Name, face.Icon, face.Glyph, face.Tag, sub, Fmt.Bytes(a.NetIn), Fmt.Bytes(a.NetOut),
                    Fmt.Bytes(a.NetIn + a.NetOut), a.IsTunnel ? 0 : (double)(a.NetIn + a.NetOut) / max, a.IsTunnel, !blocked,
                    canBlock && !PermissionState.IsOff(Feature.Blocking));
            }).ToList();

        // A refresh changes only the figures that moved; a new period starts again from the top.
        var key = $"{_period.Kind}:{_period.From}:{network}:{q}";
        _busy = true; // new rows' switches raise Toggled as they're filled in; ignore those
        _rows.Sync(rows);
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => _busy = false);
        if (key != _shown && _rows.Count > 0) List.ScrollIntoView(_rows[0]);
        _shown = key;
        Empty.Text = L.T(q.Length > 0 ? "No app matches." : network is null ? "No app has used the internet in this period." : "No app has used the internet on this network in this period.");
        Empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnSearch(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args) => _ = Refresh();

    private async void OnToggle(object sender, RoutedEventArgs e)
    {
        // The switch's own row, as it is now: a recycled or refreshed row sets the switch to that row's state first,
        // so only a click leaves the two different.
        if (_busy || sender is not ToggleSwitch { DataContext: AppItem { Row: var row } } box || box.IsOn == row.Allowed) return;
        var block = !box.IsOn;
        box.IsEnabled = false;
        try
        {
            foreach (var id in AppBlocks.ToChange(_rowsOf.GetValueOrDefault(row.Id) ?? [], block)) await Service.Do("block", id, block);
            ErrorBar.IsOpen = false;
        }
        catch (Exception ex)
        {
            _busy = true;
            box.IsOn = !box.IsOn;
            _busy = false;
            ErrorBar.Title = L.F(block ? "Couldn't block {0}" : "Couldn't unblock {0}", row.Name);
            ErrorBar.Message = ex.Message;
            ErrorBar.IsOpen = true;
        }
        finally { box.IsEnabled = row.CanBlock; }
        _fresh = true;
        await Refresh();
    }

    private void OnOpen(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not AppItem { Row: var row }) return;
        AppPage.Open(row.Id, _period);
        MainWindow.Instance?.Navigate("app");
    }
}
