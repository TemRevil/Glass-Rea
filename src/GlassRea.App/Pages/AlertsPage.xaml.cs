using GlassRea.App.Support;
using GlassRea.Core.Look;
using GlassRea.Core.Protocol;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using GlassRea.Core.Alerts;
using GlassRea.Core.Text;

namespace GlassRea.App.Pages;

/// <param name="Detail">What it's about, on one line under the title (a new app's program file); the rest of the words are in <paramref name="Body"/>, behind the (i).</param>
public sealed record AlertRow(long Id, string Title, string Detail, string Body, string When, string Glyph)
{
    public Visibility DetailShown => Detail.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
}

public sealed partial class AlertsPage : UserControl, IPage
{
    private readonly LiveList<AlertItem, AlertRow> _rows = new(a => a.Id);

    public AlertsPage()
    {
        InitializeComponent();
        List.ItemsSource = _rows;
    }

    public TimeSpan RefreshEvery => TimeSpan.FromSeconds(10);

    public static string Glyph(string kind) => kind switch
    {
        "limit" => "",       // gauge
        "new_device" => "",  // wifi
        "new_app" => "",     // apps
        "device_left" => "\uE711",  // cross
        "device_back" => "\uE73E",  // check mark
        _ => "",             // bell
    };

    public async Task Refresh()
    {
        var alerts = await Service.Call<List<AlertInfo>>("alerts", afterId: 0);
        var rows = alerts.OrderByDescending(a => a.Time).Select(a =>
        {
            var (title, body) = AlertText.Of(a);
            // A new app's words end with its program file, on a line of its own.
            var lines = body.Split('\n');
            var detail = a.Kind == "new_app" && lines.Length > 1 ? lines[^1].Trim() : "";
            return new AlertRow(a.Id, title, detail, detail.Length > 0 ? string.Join("\n", lines[..^1]) : body, Fmt.DateTime(a.Time), Glyph(a.Kind));
        }).ToList();
        _rows.Sync(rows);
        CountText.Text = rows.Count == 1 ? L.T("1 alert") : L.F("{0} alerts", rows.Count);
        Empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnSettings(object sender, RoutedEventArgs e) => MainWindow.Instance?.Navigate("settings");
}
