using System.Globalization;
using GlassRea.App.Controls;
using GlassRea.App.Support;
using GlassRea.Core.Alerts;
using GlassRea.Core.Paths;
using GlassRea.Core.Protocol;
using GlassRea.Core.Updates;
using GlassRea.Core.Usage;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Microsoft.Win32;
using Path = System.IO.Path;
using GlassRea.Core.Text;

namespace GlassRea.App.Pages;

public sealed partial class SettingsPage : UserControl, IPage
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunName = "Glass-Rea";
    /// <summary>The Store copy's startup task (Store\Package.appxmanifest).</summary>
    private const string StartupTaskId = "GlassReaAtSignIn";
    private const double Gb = 1024d * 1024 * 1024;
    private static readonly string[] PriorityValues = [Priority.Normal, Priority.AboveNormal, Priority.High];
    private static int _section; // the section stays picked between visits
    public const int About = 4;
    private static event Action<int>? SectionRequested;
    private bool _checking, _installing;
    private readonly Dictionary<string, Button> _swatches = [];
    private readonly Grid[] _sections;
    private bool _loading = true, _loaded, _showingStartup;

    public SettingsPage()
    {
        InitializeComponent();
        _sections = [GeneralSection, NotificationsSection, DataSection, AppearanceSection, AboutSection];
        SectionPick.SetItems(L.T("General"), L.T("Notifications"), L.T("Data"), L.T("Appearance"), L.T("About"));
        SectionPick.SelectionChanged += i => ShowSection(i, animate: true);
        ShowSection(_section, animate: false);
        PriorityPick.SetItems(L.T("Normal"), L.T("Above normal"), L.T("High"));
        PriorityPick.SelectionChanged += OnPriority;
        MonthDayPick.ItemsSource = Enumerable.Range(1, 31).Select(L.Ordinal).ToList();
        WeekPick.SetItems(Cycle.WeekStarts.Select(d => L.T(d.ToString())).ToArray());
        WeekPick.SelectionChanged += _ => OnCycle(WeekPick, null!);
        ShowLocalSettings();
        ThemePick.SetItems(L.T("System"), L.T("Light"), L.T("Dark"));
        // Each language in its own words, so anyone can find theirs. Until one is picked, Windows' language is used.
        LanguagePick.ItemsSource = new List<string> { "English", "中文" };
        LanguagePick.SelectedIndex = L.Current == L.Chinese ? 1 : 0;
        LanguagePick.SelectionChanged += (_, _) => OnLanguage(LanguagePick.SelectedIndex);
        ThemePick.SelectionChanged += i => Appearance.Update(s => s.Theme = (ThemeChoice)i);
        Swatches.ItemsSource = Appearance.Palettes.Select(Swatch).ToList();
        BuildGlassControls();
        ShowAppearance();
        Unloaded += (_, _) => Appearance.Changed -= ShowAppearance;
        Loaded += (_, _) => { ShowAppearance(); Appearance.Changed += ShowAppearance; };
        VersionText.Text = L.F(Packaging.IsPackaged ? "Version {0}, from the Microsoft Store" : "Version {0}", Updater.Current.ToString(3));
        AutoUpdateBox.IsOn = Preferences.State.CheckForUpdates;
        if (Packaging.IsPackaged) CheckButton.Visibility = AutoUpdateRow.Visibility = Visibility.Collapsed;
        // Only the Store copy has a listing to rate.
        if (Packaging.IsPackaged) RateButton.Visibility = Visibility.Visible;
        ShowUpdate();
        // The page is kept between visits: listen only while it's on screen.
        Unloaded += (_, _) => { SectionRequested -= OnSectionRequested; Updater.Checked -= OnUpdateChecked; };
        Loaded += (_, _) =>
        {
            SectionRequested += OnSectionRequested;
            Updater.Checked += OnUpdateChecked;
            if (SectionPick.SelectedIndex != _section) ShowSection(_section, animate: false);
            ShowUpdate();
        };
        _loading = false;
    }

    /// <summary>Makes Settings open on <paramref name="section"/>, now if it's showing, or the next time it is.</summary>
    public static void Open(int section)
    {
        _section = section;
        SectionRequested?.Invoke(section);
    }

    private void OnSectionRequested(int section) => DispatcherQueue.TryEnqueue(() => ShowSection(section, animate: true));

    private void OnUpdateChecked() => DispatcherQueue.TryEnqueue(ShowUpdate);

    // ---------- updates ----------

    private void ShowUpdate()
    {
        if (Packaging.IsPackaged)
        {
            UpdateText.Text = L.T("The Microsoft Store keeps Glass-Rea up to date: it installs each new version by itself, keeping your history and settings.");
            return;
        }
        if (_installing) return;
        var release = Updater.Available;
        if (release is not null)
        {
            UpdateText.Text = release.Published > DateTimeOffset.MinValue
                ? L.F("Version {0} is available, released {1}. You have {2}. Your history and settings are kept.",
                    release.Version.ToString(3), Fmt.Date(release.Published.ToUnixTimeSeconds()), Updater.Current.ToString(3))
                : L.F("Version {0} is available. You have {1}. Your history and settings are kept.", release.Version.ToString(3), Updater.Current.ToString(3));
            // GitHub's notes are written in English.
            ReleaseNotes.Text = Releases.PlainNotes(release.Notes) is { Length: > 0 } notes ? notes : L.T("No notes were published with this release.");
            ReleaseLink.NavigateUri = new Uri(release.PageUrl);
            ReleasePanel.Visibility = Visibility.Visible;
        }
        else
        {
            UpdateText.Text = Updater.LastChecked is { } at
                ? L.F("You have the latest version, {0}. Checked {1}.", Updater.Current.ToString(3), Fmt.Ago(at.ToUnixTimeSeconds()))
                : L.T("Glass-Rea's releases are published on GitHub. Check to see if there's a newer one.");
            ReleasePanel.Visibility = Visibility.Collapsed;
        }
    }

    private async void OnCheckUpdates(object sender, RoutedEventArgs e)
    {
        if (_checking) return;
        _checking = true;
        CheckButton.IsEnabled = false;
        CheckRing.IsActive = true;
        CheckRing.Visibility = Visibility.Visible;
        CheckLabel.Text = L.T("Checking");
        try
        {
            await Updater.Check();
            ShowUpdate();
        }
        catch (UpdateException ex) { UpdateText.Text = ex.Message; }
        finally
        {
            _checking = false;
            CheckButton.IsEnabled = true;
            CheckRing.IsActive = false;
            CheckRing.Visibility = Visibility.Collapsed;
            CheckLabel.Text = L.T("Check now");
        }
    }

    private async void OnInstallUpdate(object sender, RoutedEventArgs e)
    {
        if (Updater.Available is not { } release || _installing) return;
        _installing = true;
        InstallButton.IsEnabled = CheckButton.IsEnabled = false;
        DownloadBar.Value = 0;
        DownloadBar.Visibility = Visibility.Visible;
        UpdateText.Text = L.F("Downloading version {0} ({1})...", release.Version.ToString(3), Fmt.Bytes(release.SetupSize));
        try
        {
            var path = await Updater.Download(release, new Progress<double>(p => DownloadBar.Value = p));
            UpdateText.Text = L.T("Downloaded and checked: it's the release's own file, properly signed. Windows will ask to let the setup make changes; it closes this window and opens the new version when it's done.");
            await Updater.Install(path);
        }
        catch (UpdateException ex) { UpdateText.Text = ex.Message; }
        finally
        {
            _installing = false;
            InstallButton.IsEnabled = CheckButton.IsEnabled = true;
            DownloadBar.Visibility = Visibility.Collapsed;
        }
    }

    private void OnAutoUpdate(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        Preferences.Update(p => p.CheckForUpdates = AutoUpdateBox.IsOn);
    }

    public TimeSpan RefreshEvery => TimeSpan.FromSeconds(5);

    private void ShowSection(int index, bool animate)
    {
        _section = index;
        SectionPick.SelectedIndex = index;
        for (var i = 0; i < _sections.Length; i++) _sections[i].Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
        if (animate) Motion.Stagger(_sections[index], startDelayMs: 0);
    }

    // ---------- this PC: startup, window, notifications ----------

    private void ShowLocalSettings()
    {
        if (Packaging.IsPackaged) _ = ShowStartupTask();
        else
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKey);
            var entry = run?.GetValue(RunName) as string;
            StartupBox.IsOn = entry is not null;
            StartHiddenBox.IsOn = entry is null || entry.Contains("--tray", StringComparison.Ordinal);
            StartHiddenBox.IsEnabled = StartupBox.IsOn;
        }
        var p = Preferences.State;
        MinimizeTrayBox.IsOn = p.MinimizeToTray;
        CloseTrayBox.IsOn = p.CloseToTray;
        ShowNotifyBox.IsOn = p.ShowNotifications;
        QuestionsBox.IsOn = Preferences.QuestionsAllowed;
    }

    /// <summary>
    /// The Store copy starts at sign-in through its startup task, which Windows' Settings > Apps > Startup also turns
    /// on and off. Turned off there, only there can it be turned on again.
    /// </summary>
    private async Task ShowStartupTask()
    {
        var task = await Windows.ApplicationModel.StartupTask.GetAsync(StartupTaskId);
        _showingStartup = true;
        StartupBox.IsOn = task.State is Windows.ApplicationModel.StartupTaskState.Enabled or Windows.ApplicationModel.StartupTaskState.EnabledByPolicy;
        StartupBox.IsEnabled = task.State is Windows.ApplicationModel.StartupTaskState.Enabled or Windows.ApplicationModel.StartupTaskState.Disabled;
        Say(StartupCaption, task.State switch
        {
            Windows.ApplicationModel.StartupTaskState.DisabledByUser => L.T("Turned off in Windows' Settings > Apps > Startup; turn it on there"),
            Windows.ApplicationModel.StartupTaskState.DisabledByPolicy or Windows.ApplicationModel.StartupTaskState.EnabledByPolicy => L.T("Set by your organization"),
            _ => null,
        });
        StartHiddenBox.IsOn = Preferences.State.StartHidden;
        StartHiddenBox.IsEnabled = StartupBox.IsOn;
        _showingStartup = false;
    }

    private async Task SetStartupTask(bool on)
    {
        var task = await Windows.ApplicationModel.StartupTask.GetAsync(StartupTaskId);
        if (on) await task.RequestEnableAsync();
        else task.Disable();
        await ShowStartupTask();
    }

    private async void OnDeleteHistory(object sender, RoutedEventArgs e)
    {
        var ask = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = Appearance.IsDark ? ElementTheme.Dark : ElementTheme.Light, // a popup, outside the window's theme
            Title = L.T("Delete history?"),
            Content = L.T("Usage, connections, devices and alerts recorded so far are removed. Settings and blocks stay."),
            PrimaryButtonText = L.T("Delete"),
            CloseButtonText = L.T("Cancel"),
            DefaultButton = ContentDialogButton.Close,
        };
        if (await ask.ShowAsync() != ContentDialogResult.Primary) return;
        DeleteHistoryButton.IsEnabled = false;
        try
        {
            await Service.Do("history.delete");
            Say(DeleteHistoryCaption, L.T("Deleted. What's recorded from now on shows as usual."));
        }
        catch (Exception ex) when (Service.IsOffline(ex) || ex is ServiceException)
        {
            Say(DeleteHistoryCaption, L.F("Couldn't delete it: {0}", L.T(ex.Message)));
        }
        finally { DeleteHistoryButton.IsEnabled = true; }
    }

    private void OnStartup(object sender, RoutedEventArgs e)
    {
        if (_loading || _showingStartup) return;
        StartHiddenBox.IsEnabled = StartupBox.IsOn;
        if (Packaging.IsPackaged)
        {
            Preferences.Update(p => p.StartHidden = StartHiddenBox.IsOn);
            if (ReferenceEquals(sender, StartupBox)) _ = SetStartupTask(StartupBox.IsOn);
            return;
        }
        using var run = Registry.CurrentUser.CreateSubKey(RunKey);
        if (StartupBox.IsOn) run.SetValue(RunName, $"\"{Environment.ProcessPath}\"" + (StartHiddenBox.IsOn ? " --tray" : ""));
        else run.DeleteValue(RunName, false);
    }

    private void OnWindowPrefs(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        Preferences.Update(p =>
        {
            p.MinimizeToTray = MinimizeTrayBox.IsOn;
            p.CloseToTray = CloseTrayBox.IsOn;
            p.ShowNotifications = ShowNotifyBox.IsOn;
        });
    }

    /// <summary>Off, Glass-Rea stops looking for question sets (Support/QuestionSets.cs) and offers none.</summary>
    private void OnQuestions(object sender, RoutedEventArgs e)
    {
        if (_loading || QuestionsBox.IsOn == Preferences.QuestionsAllowed) return;
        Preferences.Update(p => p.QuestionsOn = QuestionsBox.IsOn);
    }

    private void OnUltra(object sender, RoutedEventArgs e)
    {
        if (_loading || UltraBox.IsOn == Appearance.State.UltraPerformance) return;
        Appearance.Update(s => s.UltraPerformance = UltraBox.IsOn);
    }

    private void OnTestNotify(object sender, RoutedEventArgs e) =>
        App.Current.Notify(L.T("Notifications are working"),
            L.T("This is how Glass-Rea tells you about new apps, new devices and data limits. Click one to see it on the Alerts page."),
            evenWhenOff: true);

    private async void OnPriority(int index)
    {
        if (_loading || !_loaded) return;
        var value = PriorityValues[index];
        var error = await Save(new() { [SettingKeys.Priority] = value });
        var self = Priority.ApplyToSelf(value);
        Say(PriorityNote, error ?? (self
            ? L.T(index switch { 0 => "Saved. Glass-Rea runs at normal priority.", 1 => "Saved. Windows now gives Glass-Rea above normal priority.", _ => "Saved. Windows now gives Glass-Rea high priority." })
            : L.T("Saved for the service, but Windows refused it for this window.")));
    }


    // ---------- appearance (kept on this PC, applied at once) ----------

    private Button Swatch(PaletteDef p)
    {
        var dot = new Ellipse
        {
            Width = 18, Height = 18,
            Fill = new LinearGradientBrush
            {
                StartPoint = new(0, 0), EndPoint = new(1, 1),
                GradientStops =
                {
                    new GradientStop { Offset = 0.5, Color = p.LightAccent },
                    new GradientStop { Offset = 0.5, Color = p.DarkAccent },
                },
            },
            Stroke = new SolidColorBrush(Appearance.WithAlpha(Microsoft.UI.Colors.Gray, 0.35)),
            StrokeThickness = 1,
        };
        var b = new Button
        {
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { dot, new TextBlock { Text = L.T(p.Name) } } },
            CornerRadius = new CornerRadius(17),
            Padding = new Thickness(7, 4, 12, 4),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
        };
        AutomationProperties.SetName(b, L.F("{0} accent", L.T(p.Name)));
        b.Click += (_, _) => Appearance.Update(s => { s.Palette = p.Key; s.FollowWindowsAccent = false; });
        _swatches[p.Key] = b;
        return b;
    }

    private void ShowAppearance()
    {
        _loading = true;
        var s = Appearance.State;
        ThemePick.SelectedIndex = (int)s.Theme;
        UltraBox.IsOn = s.UltraPerformance;
        FollowBox.IsOn = s.FollowWindowsAccent;
        foreach (var (key, b) in _swatches)
        {
            var on = !s.FollowWindowsAccent && key == s.Palette;
            b.IsEnabled = !s.FollowWindowsAccent;
            b.BorderThickness = new Thickness(on ? 2 : 1);
            b.BorderBrush = on ? (Brush)Application.Current.Resources["AccentBrush"] : (Brush)Application.Current.Resources["CardStrokeBrush"];
        }
        Swatches.Opacity = s.FollowWindowsAccent ? 0.45 : 1;
        foreach (var (def, slider, value) in _glassRows)
        {
            var v = def.Get(s);
            if ((int)Math.Round(slider.Value) != v) slider.Value = v;
            value.Text = def.Show(v);
        }
        var tint = Appearance.ParseTint(s.TintColor) ?? Microsoft.UI.Colors.White;
        _tintSwatch!.Fill = new SolidColorBrush(tint);
        _tintHex!.Text = s.TintColor;
        if (_tintPicker!.Color != tint) _tintPicker.Color = tint;
        _loading = false;
    }

    private void OnFollow(object sender, RoutedEventArgs e)
    {
        if (!_loading) Appearance.Update(s => s.FollowWindowsAccent = FollowBox.IsOn);
    }

    /// <summary>One glass slider: what it's called, what it does, its range, and how it reads and writes the setting.</summary>
    private sealed record GlassSetting(string Label, string Caption, int Min, int Max,
        Func<AppearanceState, int> Get, Action<AppearanceState, int> Set, Func<int, string> Show);

    private readonly List<(GlassSetting Def, Slider Slider, TextBlock Value)> _glassRows = [];
    private Rectangle? _tintSwatch;
    private TextBlock? _tintHex;
    private ColorPicker? _tintPicker;

    private static string Number(int v) => v.ToString(CultureInfo.InvariantCulture);
    private static string Percent(int v) => $"{Number(v)}%";

    /// <summary>The same controls as RealGlass's, in its order (Frosting is Blur, Glass opacity the inverse of Glass).</summary>
    private static readonly GlassSetting[] GlassSettings =
    [
        new(L.T("Chromatic aberration"), L.T("Splits light into its colours at the edge, like a prism"), 0, 100,
            s => s.Aberration, (s, v) => s.Aberration = v, Number),
        new(L.T("Frosting"), L.T("How much the glass softens what's behind it"), 0, 100, s => s.Blur, (s, v) => s.Blur = v, Number),
        new(L.T("Glass opacity"), L.T("How solid the glass and the cards are"), 0, 100,
            s => 100 - s.Glass, (s, v) => s.Glass = 100 - v, Percent),
        new(L.T("Light strength"), L.T("How brightly the edge catches the light"), 0, 300, s => s.Light, (s, v) => s.Light = v, Percent),
        new(L.T("Edge smoothness"), L.T("How softly the glass fades in at its edge"), 0, 100, s => s.Softness, (s, v) => s.Softness = v, Percent),
        new(L.T("Refraction index"), L.T("How strongly the edge bends what's behind it. Glass is 1.50, diamond 2.42"), 110, 250,
            s => s.Ior, (s, v) => s.Ior = v, v => (v / 100.0).ToString("0.00", CultureInfo.InvariantCulture)),
        new(L.T("Corner radius"), L.T("How round the corners are, as a share of each shape's own"), 0, 100,
            s => s.Corners, (s, v) => s.Corners = v, Percent),
        new(L.T("Specular shininess"), L.T("Higher makes the highlight smaller and sharper"), 1, 100,
            s => s.Shininess, (s, v) => s.Shininess = v, Number),
        new(L.T("Thickness"), L.T("How tall the edge stands. Thicker glass bends light further"), 10, 300,
            s => s.Thickness, (s, v) => s.Thickness = v, Percent),
        new(L.T("Tint strength"), L.T("How much the tint colour shows"), 0, 100, s => s.Tint, (s, v) => s.Tint = v, Percent),
    ];

    /// <summary>The glass settings shown without opening "More glass settings": how soft, how solid, how round.</summary>
    private static readonly int[] Everyday = [1, 2, 6];

    private void BuildGlassControls()
    {
        var rows = GlassSettings.Select(GlassRow).ToList();
        Fill(GlassGrid, Everyday.Select(i => rows[i]).ToList());
        var more = rows.Where((_, i) => !Everyday.Contains(i)).ToList();
        more.Insert(more.Count - 1, TintColourRow()); // the colour sits just before its strength
        Fill(MoreGlassGrid, more);
    }

    private static void Fill(Grid grid, List<Border> cells)
    {
        for (var i = 0; i < cells.Count; i++)
        {
            if (i % 3 == 0) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(cells[i], i / 3);
            Grid.SetColumn(cells[i], i % 3);
            grid.Children.Add(cells[i]);
        }
    }

    private Border GlassRow(GlassSetting def)
    {
        var value = new TextBlock { HorizontalAlignment = HorizontalAlignment.Right, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
        var slider = new Slider { Minimum = def.Min, Maximum = def.Max, StepFrequency = 1 };
        AutomationProperties.SetName(slider, def.Label);
        slider.ValueChanged += (_, e) =>
        {
            if (!_loading) Appearance.Update(s => def.Set(s, (int)Math.Round(e.NewValue)));
        };
        _glassRows.Add((def, slider, value));
        return Cell(def.Label, def.Caption, value, slider);
    }

    private Border TintColourRow()
    {
        _tintSwatch = new Rectangle
        {
            Width = 18, Height = 18, RadiusX = 9, RadiusY = 9, StrokeThickness = 1,
            Stroke = new SolidColorBrush(Appearance.WithAlpha(Microsoft.UI.Colors.Gray, 0.35)),
        };
        _tintHex = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        _tintPicker = new ColorPicker
        {
            IsAlphaEnabled = false, IsMoreButtonVisible = false, IsColorSliderVisible = true,
            IsColorChannelTextInputVisible = false, IsHexInputVisible = true, ColorSpectrumShape = ColorSpectrumShape.Ring,
        };
        _tintPicker.ColorChanged += (_, e) =>
        {
            if (!_loading) Appearance.Update(s => s.TintColor = Appearance.ToHex(e.NewColor));
        };
        var pick = new Button
        {
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _tintSwatch, _tintHex } },
            Flyout = new Flyout { Content = _tintPicker },
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
        };
        AutomationProperties.SetName(pick, L.T("Tint colour"));
        return Cell(L.T("Tint colour"), L.T("What the glass is tinted with"), null, pick);
    }

    /// <summary>A label with its (i), the value on the right, and the control under them.</summary>
    private static Border Cell(string label, string caption, TextBlock? value, FrameworkElement control)
    {
        var title = new Grid
        {
            Children =
            {
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 4,
                    Children = { new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center }, new InfoTip { Text = caption } },
                },
            },
        };
        if (value is not null) { value.VerticalAlignment = VerticalAlignment.Center; title.Children.Add(value); }
        return new Border
        {
            Style = (Style)Application.Current.Resources["Row"],
            Child = new StackPanel { Spacing = 4, Children = { title, control } },
        };
    }

    private void OnResetGlass(object sender, RoutedEventArgs e) => Appearance.Update(s => s.ResetGlass());

    // ---------- service settings (saved to the service as you change them) ----------

    // ---------- logs ----------

    private string? _serviceVersion;

    /// <summary>
    /// Packs the logs into a .zip in the temp folder, shows it in Explorer and opens a new email to the developer,
    /// since an email link can't attach a file itself.
    /// </summary>
    private async void OnSendLogs(object sender, RoutedEventArgs e)
    {
        SendLogsButton.IsEnabled = false;
        try
        {
            var dir = Path.Combine(Path.GetTempPath(), "Glass-Rea");
            Directory.CreateDirectory(dir);
            var zip = Path.Combine(dir, LogsFileName() + ".zip");
            await Task.Run(() => { using var file = File.Create(zip); Log.Bundle(file, _serviceVersion); });
            System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{zip}\"");
            var body = $"What happened (and roughly when):\r\n\r\n\r\n\r\nThe logs are attached: {Path.GetFileName(zip)}";
            await Windows.System.Launcher.LaunchUriAsync(new Uri($"mailto:{LogsTo}?subject={Uri.EscapeDataString($"Glass-Rea {Updater.Current.ToString(3)} logs")}&body={Uri.EscapeDataString(body)}"));
            ShowLogs(InfoBarSeverity.Informational, L.T("Attach the file Explorer is showing"),
                L.F("Your email app should have opened a message to {0}. Drag {1} into it, say what happened, and send it.", LogsTo, Path.GetFileName(zip)));
        }
        catch (Exception ex)
        {
            Log.Error("Settings", "Couldn't prepare the logs to email", ex);
            ShowLogs(InfoBarSeverity.Error, L.T("Couldn't prepare the logs"), ex.Message);
        }
        finally { SendLogsButton.IsEnabled = true; }
    }

    private async void OnSaveLogs(object sender, RoutedEventArgs e)
    {
        SaveLogsButton.IsEnabled = false;
        try
        {
            var picker = new Windows.Storage.Pickers.FileSavePicker { SuggestedFileName = LogsFileName(), SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.Desktop };
            picker.FileTypeChoices.Add(L.T("Zip file"), [".zip"]);
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(MainWindow.Instance));
            if (await picker.PickSaveFileAsync() is not { } target) return;
            await Task.Run(() => { using var file = File.Create(target.Path); Log.Bundle(file, _serviceVersion); });
            ShowLogs(InfoBarSeverity.Success, L.T("Logs saved"), target.Path);
        }
        catch (Exception ex)
        {
            Log.Error("Settings", "Couldn't save the logs", ex);
            ShowLogs(InfoBarSeverity.Error, L.T("Couldn't save the logs"), ex.Message);
        }
        finally { SaveLogsButton.IsEnabled = true; }
    }

    /// <summary>Windows' rating dialog for Glass-Rea, as the rating bar opens it. Offered even after a rating, to change it.</summary>
    private async void OnFeedback(object sender, RoutedEventArgs e) => await SurveyDialog.Open(XamlRoot);

    private async void OnRate(object sender, RoutedEventArgs e)
    {
        if (MainWindow.Instance is { } window) await Rating.Request(window);
    }

    private void OnOpenLogs(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(Log.File.Directory);
        System.Diagnostics.Process.Start("explorer.exe", $"\"{Log.File.Directory}\"");
    }

    private const string LogsTo = "temrevil@gmail.com";

    private static string LogsFileName() => "Glass-Rea logs " + DateTime.Now.ToString("yyyy-MM-dd HH-mm", System.Globalization.CultureInfo.InvariantCulture);

    private void ShowLogs(InfoBarSeverity severity, string title, string message)
    {
        LogsBar.Severity = severity;
        LogsBar.Title = title;
        LogsBar.Message = message;
        LogsBar.IsOpen = true;
    }

    public async Task Refresh()
    {
        var status = await Service.Call<ServiceStatus>("status");
        _serviceVersion = status.Version;
        var allowed = status.Permissions;
        var recording = status.Capturing ? L.F("Recording since {0}.", Fmt.DateTime(status.TrackingSince))
            : allowed is { Usage: false } ? L.F("Not recording: {0}.", PermissionText.OffTitle(Feature.Usage))
            : L.F("Not recording: {0}.", status.CaptureError ?? L.T("starting"));
        var history = allowed is { History: false } && status.HistoryImport == "pending"
            ? PermissionText.OffTitle(Feature.History) : HistoryState(status.HistoryImport);
        ServiceText.Text = $"{recording}\n{L.F("Windows history: {0}.", history)}\n{L.F("Data is kept in {0}.", @"C:\ProgramData\Glass-Rea")}";
        // A service older than 1.2.8 asks nothing and can't delete history.
        PermissionsCard.Visibility = allowed is null ? Visibility.Collapsed : Visibility.Visible;
        ShowNetworks();
        if (_loaded) return; // load once per visit so typing is never overwritten

        var s = await Service.Call<Dictionary<string, string>>("settings");
        _loading = true;
        DailyBox.Text = ToGb(s.GetValueOrDefault(SettingKeys.DailyLimit));
        MonthlyBox.Text = ToGb(s.GetValueOrDefault(SettingKeys.MonthlyLimit));
        NewAppBox.IsOn = s.GetValueOrDefault(SettingKeys.AlertNewApp) == "true";
        NewDeviceBox.IsOn = s.GetValueOrDefault(SettingKeys.AlertNewDevice) == "true";
        PresenceBox.IsOn = s.GetValueOrDefault(SettingKeys.AlertDevicePresence) == "true";
        TunnelBox.Text = string.Join(", ", TunnelProcesses.Own(s.GetValueOrDefault(SettingKeys.TunnelProcesses)));
        KnownTunnels.Text = L.Sentences(
            L.T("A VPN, or a proxy tool your apps go through, takes their traffic and sends it again as its own. Glass-Rea already counts each app by itself, so that copy is the same data twice. It's listed, but never added to your totals."),
            L.F("Known already: {0}.", L.List(TunnelProcesses.Shown(WindowsRegion.Current()).Select(k => k.Name))));
        PriorityPick.SelectedIndex = Math.Max(0, Array.IndexOf(PriorityValues, s.GetValueOrDefault(SettingKeys.Priority)));
        var day = Cycle.ParseMonthDay(s.GetValueOrDefault(SettingKeys.MonthStartDay));
        MonthDayPick.SelectedIndex = day - 1;
        WeekPick.SelectedIndex = Math.Max(0, Array.IndexOf(Cycle.WeekStarts, Cycle.ParseWeekStart(s.GetValueOrDefault(SettingKeys.WeekStart))));
        MonthlyResetText.Text = L.F("Starts again on the {0}", L.Ordinal(day));
        _loading = false;
        _loaded = true;
    }

    // ---------- networks ----------

    private string _networksShown = "";

    /// <summary>Each network use was counted on, by the name you gave it or Windows' name; rebuilt only when that changed.</summary>
    private void ShowNetworks()
    {
        var known = Networks.Known.Where(n => n.Id != NetworkLabel.Unknown).ToList();
        var rows = known.Select(n => (Network: n, Note: NetworkNote(n))).ToList();
        var shape = string.Join("\n", rows.Select(r => $"{r.Network.Id}\t{NetworkLabel.For(r.Network)}\t{r.Note}"));
        if (shape == _networksShown) return;
        _networksShown = shape;
        NetworkRows.Children.Clear();
        foreach (var (network, note) in rows) NetworkRows.Children.Add(NetworkRow(network, note));
        NoNetworks.Visibility = known.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static string NetworkNote(NetworkInfo n)
    {
        var notes = new List<string>();
        if (NetworkKinds.Display(n.Kind) is { } kind) notes.Add(kind);
        notes.Add(n.Current ? L.T("connected now") : L.F("last used {0}", Fmt.Ago(n.LastSeen)));
        if (!string.IsNullOrWhiteSpace(n.CustomName) && n.Name.Length > 0) notes.Add(L.F("Windows calls it {0}", n.Name));
        var text = L.List(notes);
        return char.ToUpperInvariant(text[0]) + text[1..];
    }

    private Border NetworkRow(NetworkInfo n, string note)
    {
        var name = NetworkLabel.For(n);
        var rename = new Button
        {
            Width = 30, Height = 30, Padding = new Thickness(0), BorderThickness = new Thickness(0), VerticalAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            Content = new FontIcon { Glyph = "\uE70F", FontSize = 13, Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"] },
        };
        AutomationProperties.SetName(rename, L.F("Rename {0}", name));
        ToolTipService.SetToolTip(rename, L.T("Rename"));
        rename.Click += (_, _) => RenameFlyout.Show(rename, n.CustomName ?? "", n.Name, L.T("Use Windows' name"), NetworkLabel.MaxNameLength,
            text => Service.Do("network.rename", settings: new() { ["name"] = text }, network: n.Id),
            async () => { Networks.Use(await Service.Call<List<NetworkInfo>>("networks")); ShowNetworks(); });
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(new TextBlock { Text = name, TextTrimming = TextTrimming.CharacterEllipsis });
        words.Children.Add(new TextBlock { Text = note, Style = (Style)Application.Current.Resources["Caption"] });
        var grid = new Grid { ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(rename, 1);
        grid.Children.Add(words);
        grid.Children.Add(rename);
        return new Border { Style = (Style)Application.Current.Resources["Row"], Child = grid };
    }

    private async void OnCycle(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || !_loaded || MonthDayPick.SelectedIndex < 0 || WeekPick.SelectedIndex < 0) return;
        var day = MonthDayPick.SelectedIndex + 1;
        var values = new Dictionary<string, string>
        {
            [SettingKeys.MonthStartDay] = day.ToString(CultureInfo.InvariantCulture),
            [SettingKeys.WeekStart] = Cycle.WeekStartKey(Cycle.WeekStarts[WeekPick.SelectedIndex]),
        };
        var error = await Save(values);
        if (error is null) Periods.Use(values);
        MonthlyResetText.Text = L.F("Starts again on the {0}", L.Ordinal(day));
        var (from, to, _) = Periods.Range(Periods.Kind.Month, DateTime.Today);
        Say(CycleNote, error ?? L.F("Saved. This month now runs {0} to {1}.", Fmt.Date(from), Fmt.Date(to - 86400)));
    }

    /// <summary>A note under a setting: shown only when there's something to say (saved, an error, a state).</summary>
    private static void Say(TextBlock note, string? text)
    {
        note.Text = text ?? "";
        note.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    private static string ToGb(string? bytes) => long.TryParse(bytes, out var b) && b > 0 ? Fmt.Number(b / Gb) : "";

    private static string? FromGb(string text, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(text)) return "0";
        if (!Fmt.TryParseNumber(text, out var gb) || gb < 0) { error = L.F("\"{0}\" isn't a number of GB. Use digits, like 50 or 2.5.", text.Trim()); return null; }
        return ((long)Math.Round(gb * Gb)).ToString(CultureInfo.InvariantCulture);
    }

    private async void OnLimits(object sender, RoutedEventArgs e)
    {
        if (_loading || !_loaded) return;
        var daily = FromGb(DailyBox.Text, out var e1);
        var monthly = FromGb(MonthlyBox.Text, out var e2);
        if ((e1 ?? e2) is { } err) { Say(LimitsNote, err); return; }
        // Show what was understood, in Latin digits, whatever keyboard it was typed on.
        DailyBox.Text = ToGb(daily);
        MonthlyBox.Text = ToGb(monthly);
        Say(LimitsNote, await Save(new() { [SettingKeys.DailyLimit] = daily!, [SettingKeys.MonthlyLimit] = monthly! }) ?? L.T("Saved."));
    }

    private async void OnAlerts(object sender, RoutedEventArgs e)
    {
        if (_loading || !_loaded) return;
        await Save(new()
        {
            [SettingKeys.AlertNewApp] = NewAppBox.IsOn ? "true" : "false",
            [SettingKeys.AlertNewDevice] = NewDeviceBox.IsOn ? "true" : "false",
            [SettingKeys.AlertDevicePresence] = PresenceBox.IsOn ? "true" : "false",
        });
    }

    private async void OnTunnels(object sender, RoutedEventArgs e)
    {
        if (_loading || !_loaded) return;
        var typed = TunnelBox.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var refused = typed.Where(n => !TunnelProcesses.Usable(n)).ToArray();
        var own = TunnelProcesses.Own(string.Join(",", typed));
        TunnelBox.Text = string.Join(", ", own);
        Say(TunnelNote, await Save(new() { [SettingKeys.TunnelProcesses] = string.Join(",", own) })
            ?? (refused.Length > 0
                ? L.F("Saved, without {0}: a * needs at least 3 letters of the name beside it, and a file name has no folder.", string.Join(", ", refused))
                : L.T("Saved.")));
    }

    /// <summary>The history import's state as the service reports it, in the chosen language.</summary>
    private static string HistoryState(string state)
    {
        if (state.StartsWith("Failed: ", StringComparison.Ordinal)) return L.F("Failed: {0}", state["Failed: ".Length..]);
        var imported = System.Text.RegularExpressions.Regex.Match(state, @"^Imported: (\d+) apps, history from (\d{4}-\d{2}-\d{2})$");
        return imported.Success ? L.F("Imported: {0} apps, history from {1}", imported.Groups[1].Value, imported.Groups[2].Value) : L.T(state);
    }

    /// <summary>Settings > General > Language: kept for this Windows user, and Glass-Rea opens again in it.</summary>
    private void OnLanguage(int index)
    {
        var language = index == 1 ? L.Chinese : L.English;
        if (language == L.Current) return;
        Preferences.Update(s => s.Language = language);
        App.Current.Restart();
    }

    /// <summary>Saves to the service. Returns an error message, or null when it worked.</summary>
    private static async Task<string?> Save(Dictionary<string, string> values)
    {
        try { await Service.Do("settings.set", settings: values); return null; }
        catch (Exception ex) { return L.F("Couldn't save: {0}", L.T(ex.Message)); }
    }
}
