using GlassRea.App.Controls;
using GlassRea.App.Support;
using GlassRea.Core.Look;
using GlassRea.Core.Protocol;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using GlassRea.Core.Text;

namespace GlassRea.App.Pages;

/// <param name="Custom">The name you gave it, or "".</param>
/// <param name="Own">What it would be called without your name.</param>
/// <param name="ForgetShown">This PC and the router are always there, so they can't be taken off the list.</param>
/// <param name="Details">Its hardware address and when it was first seen, shown on hover.</param>
public sealed record DeviceRow(string Name, string Note, string Glyph, string Os, Visibility OsShown, string Ip, string Mac, string Details, string Last, bool Online,
    string Custom, string Own, bool CanForget)
{
    public Visibility NoteShown => Note.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility OnlineShown => Online ? Visibility.Visible : Visibility.Collapsed;
    public Visibility OfflineShown => Online ? Visibility.Collapsed : Visibility.Visible;
    public double Fade => Online ? 1 : 0.55;
}

/// <summary>Everything seen on the Wi-Fi: the router, this PC, phones, TVs. A new one raises an alert.</summary>
public sealed partial class DevicesPage : UserControl, IPage
{
    private readonly LiveList<DeviceItem, DeviceRow> _rows = new(d => (d.Mac, d.Ip));

    public DevicesPage()
    {
        InitializeComponent();
        List.ItemsSource = _rows;
    }

    public TimeSpan RefreshEvery => TimeSpan.FromSeconds(20);

    public async Task Refresh()
    {
        var status = await Service.Call<ServiceStatus>("status");
        var devices = await Service.Call<List<DeviceInfo>>("devices");
        var recent = status.LastDeviceScan - 600;
        var online = devices.Count(d => d.LastSeen >= recent);
        Summary.Text = status.LastDeviceScan == 0
            ? L.T("The first scan runs shortly after the service starts.")
            : L.F(online == 1 ? "1 device online, scanned {1}" : "{0} devices online, scanned {1}", online, Fmt.Ago(status.LastDeviceScan));
        PublicHint.Visibility = status.NetworkPublic ? Visibility.Visible : Visibility.Collapsed;
        if (!ScanRing.IsActive) ScanButton.IsEnabled = CanScan; // the service refuses a scan while discovery is off
        var rows = devices
            .OrderByDescending(d => d.IsGateway).ThenByDescending(d => d.IsThisPc).ThenByDescending(d => d.LastSeen >= recent)
            .ThenBy(DeviceLabel.For, StringComparer.CurrentCultureIgnoreCase)
            .Select(d =>
            {
                var name = DeviceLabel.For(d);
                var notes = new List<string>();
                if (d.IsThisPc) notes.Add(L.T("This PC"));
                else if (DeviceLabel.What(d) is { } what && !what.Equals(name, StringComparison.CurrentCultureIgnoreCase)) notes.Add(what);
                if (d.Randomized) notes.Add(L.T("Private address"));
                var os = DeviceOs.Display(d.Os) ?? "";
                return new DeviceRow(name, L.List(notes), Glyph(d), os, os.Length == 0 ? Visibility.Collapsed : Visibility.Visible,
                    d.Ip, d.Mac, $"{d.Mac}\n{L.F("First seen {0}", Fmt.Date(d.FirstSeen))}", Fmt.Ago(d.LastSeen), d.LastSeen >= recent,
                    d.CustomName ?? "", DeviceLabel.For(d with { CustomName = null }), !d.IsThisPc && !d.IsGateway);
            }).ToList();
        _rows.Sync(rows);
    }

    /// <summary>Segoe Fluent Icons for each kind of device.</summary>
    private static string Glyph(DeviceInfo d) => (d.IsGateway ? DeviceKinds.Router : d.IsThisPc ? DeviceKinds.Computer : d.Kind) switch
    {
        DeviceKinds.Router => "\uE968",
        DeviceKinds.Computer => "\uE7F8",
        DeviceKinds.Phone => "\uE8EA",
        DeviceKinds.Tablet => "\uE70A",
        DeviceKinds.Tv => "\uE7F4",
        DeviceKinds.Speaker => "\uE7F5",
        DeviceKinds.Printer => "\uE749",
        DeviceKinds.Console => "\uE7FC",
        DeviceKinds.Camera => "\uE722",
        DeviceKinds.Watch => "\uE916",
        DeviceKinds.SmartHome => "\uE80F",
        DeviceKinds.Storage => "\uEDA2",
        DeviceKinds.Network => "\uE701",
        _ => "\uE772",
    };

    private async void OnOpenNetworkSettings(object sender, RoutedEventArgs e) =>
        await Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:network-wifi"));

    /// <summary>A row's actions, in one menu: Rename, and Forget for anything but this PC and the router.</summary>
    private void OnActions(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: DeviceItem { Row: var row } } button) return;
        var menu = new MenuFlyout();
        var rename = new MenuFlyoutItem { Text = L.T("Rename"), Icon = new FontIcon { Glyph = "\uE70F" } };
        rename.Click += (_, _) => Rename(button, row);
        menu.Items.Add(rename);
        if (row.CanForget)
        {
            var forget = new MenuFlyoutItem { Text = L.T("Forget"), Icon = new FontIcon { Glyph = "\uE74D" } };
            forget.Click += (_, _) => Forget(button, row);
            menu.Items.Add(forget);
        }
        menu.ShowAt(button);
    }

    /// <summary>Your own name for a device, kept by the service; blank goes back to the name it gives itself.</summary>
    private void Rename(Button button, DeviceRow row)
    {
        RenameFlyout.Show(button, row.Custom, row.Own, L.T("Use its own name"), DeviceLabel.MaxNameLength,
            name => Service.Do("device.rename", settings: new() { ["mac"] = row.Mac, ["name"] = name }), Refresh);
    }

    /// <summary>Takes a device off the list, after asking. It comes back by itself if it's still on the network.</summary>
    private void Forget(Button button, DeviceRow row)
    {
        var error = new TextBlock { Style = (Style)Application.Current.Resources["Caption"], TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        var forget = new Button { Content = L.T("Forget"), Style = (Style)Application.Current.Resources["AccentButtonStyle"] };
        var flyout = new Flyout
        {
            Content = new StackPanel
            {
                Spacing = 12, Width = 260,
                Children =
                {
                    new TextBlock { Text = L.F("Forget {0}?", row.Name), Style = (Style)Application.Current.Resources["CardTitle"], TextWrapping = TextWrapping.Wrap },
                    new TextBlock
                    {
                        Text = row.Custom.Length > 0
                            ? L.T("It comes back by itself the next time a scan finds it on your network, under its own name rather than the one you gave it.")
                            : L.T("It comes back by itself the next time a scan finds it on your network."),
                        Style = (Style)Application.Current.Resources["Caption"], TextWrapping = TextWrapping.Wrap,
                    },
                    error, forget,
                },
            },
        };
        forget.Click += async (_, _) =>
        {
            forget.IsEnabled = false;
            try
            {
                await Service.Do("device.forget", settings: new() { ["mac"] = row.Mac });
                flyout.Hide();
                await Refresh();
            }
            catch (Exception ex) when (Service.IsOffline(ex) || ex is ServiceException)
            {
                error.Text = ex is ServiceException ? L.T(ex.Message) : L.T("The Glass-Rea service isn't answering. Try again in a moment.");
                error.Visibility = Visibility.Visible;
                forget.IsEnabled = true;
            }
        };
        flyout.ShowAt(button);
    }

    private static bool CanScan => !PermissionState.IsOff(Feature.Devices);

    /// <summary>Scans now and shows the list as soon as the scan has finished (it takes a few seconds).</summary>
    private async void OnScan(object sender, RoutedEventArgs e)
    {
        ScanButton.IsEnabled = false;
        ScanRing.IsActive = true;
        ScanRing.Visibility = Visibility.Visible;
        ScanText.Text = L.T("Scanning");
        try
        {
            var before = (await Service.Call<ServiceStatus>("status")).LastDeviceScan;
            await Service.Do("scan");
            // A scan pings the whole network and asks each device what it is; on a big network it can take a minute.
            for (var waited = 0; waited < 90; waited += 2)
            {
                await Task.Delay(TimeSpan.FromSeconds(2));
                if ((await Service.Call<ServiceStatus>("status")).LastDeviceScan != before) break;
            }
            await Refresh();
        }
        catch (Exception ex) when (Service.IsOffline(ex) || ex is ServiceException) { /* the window shows service problems */ }
        finally
        {
            ScanButton.IsEnabled = CanScan;
            ScanRing.IsActive = false;
            ScanRing.Visibility = Visibility.Collapsed;
            ScanText.Text = L.T("Scan now");
        }
    }
}
