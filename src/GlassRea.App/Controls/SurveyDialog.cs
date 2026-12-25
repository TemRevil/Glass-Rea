using GlassRea.App.Support;
using GlassRea.Core.Survey;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using GlassRea.Core.Text;

namespace GlassRea.App.Controls;

/// <summary>
/// The survey, one question at a time: would you like Glass-Rea in another language (which ones), would you like it to
/// ask for your feedback or say what's new now and then, and any notes. Opened from Settings > About >
/// Send feedback and from the main window's survey bar. Sent only on Send (Support/Survey.cs); a failure keeps what was
/// typed and says why.
/// </summary>
public sealed class SurveyDialog : ContentDialog
{
    private readonly RadioButtons _choice = new();
    private readonly RadioButtons _asks = new();
    private readonly StackPanel _languagePanel = new() { Spacing = 8, Margin = new Thickness(28, 0, 0, 0), Visibility = Visibility.Collapsed };
    private readonly List<(string Id, CheckBox Box)> _languages = [];
    private readonly TextBox _otherLanguage;
    private readonly TextBox _notes;
    private readonly InfoBar _problem = new() { Severity = InfoBarSeverity.Error, IsClosable = false };
    private readonly TextBlock _stepLabel = new();
    private readonly TextBlock _privacy = new()
    {
        TextWrapping = TextWrapping.Wrap,
        Text = L.T("Your answers are sent with this version's number, and nothing else about you or this PC."),
    };
    private readonly Border _stepHost = new();
    private readonly StackPanel _form = new() { Spacing = 16, Width = 480 }; // the same width on every step, so the dialog doesn't jump
    private readonly StackPanel[] _steps;
    private int _step;

    /// <summary>True once the answers were kept.</summary>
    public bool Sent { get; private set; }

    public static async Task<bool> Open(XamlRoot root)
    {
        // A dialog opens in a popup, outside the window's theme: give it the one on screen.
        var dialog = new SurveyDialog { XamlRoot = root, RequestedTheme = Appearance.IsDark ? ElementTheme.Dark : ElementTheme.Light };
        await dialog.ShowAsync();
        return dialog.Sent;
    }

    private SurveyDialog()
    {
        Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"];
        Title = L.T("Help shape Glass-Rea");
        CloseButtonText = L.T("Cancel");
        DefaultButton = ContentDialogButton.Primary;
        _stepLabel.Style = _privacy.Style = (Style)Application.Current.Resources["Caption"];

        _choice.Items.Add(L.T("No, English is fine"));
        _choice.Items.Add(L.T("Yes"));
        AutomationProperties.SetName(_choice, LanguageQuestion);
        _choice.SelectionChanged += (_, _) =>
        {
            _languagePanel.Visibility = _choice.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
            Refresh();
        };
        var grid = new VariableSizedWrapGrid { Orientation = Orientation.Horizontal, MaximumRowsOrColumns = 2, ItemWidth = 220 };
        foreach (var language in SurveyForm.Languages.Where(s => L.Languages.All(l => l.Id != s.Id))) // the ones it isn't in yet
        {
            var box = new CheckBox { Content = language.Name, MinWidth = 0 };
            _languages.Add((language.Id, box));
            grid.Children.Add(box);
        }
        _otherLanguage = new TextBox { Header = L.T("Another language"), PlaceholderText = L.T("Its name"), MaxLength = SurveyForm.OtherLanguageMax };
        _languagePanel.Children.Add(grid);
        _languagePanel.Children.Add(_otherLanguage);

        _asks.Items.Add(L.T("Yes, now and then"));
        _asks.Items.Add(L.T("No, please don't"));
        AutomationProperties.SetName(_asks, AsksQuestion);
        _asks.SelectionChanged += (_, _) => Refresh();

        _notes = new TextBox
        {
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Height = 130,
            MaxLength = SurveyForm.NotesMax,
            PlaceholderText = L.T("Ideas, problems, anything. Please leave out names, emails and other personal details."),
        };
        AutomationProperties.SetName(_notes, NotesQuestion);
        ScrollViewer.SetVerticalScrollBarVisibility(_notes, ScrollBarVisibility.Auto);
        _notes.TextChanged += (_, _) => Refresh();

        _steps =
        [
            Question(LanguageQuestion, _choice, _languagePanel),
            Question(AsksQuestion, _asks),
            Question(NotesQuestion, _notes),
        ];
        _form.Children.Add(_stepLabel);
        _form.Children.Add(_stepHost);
        _form.Children.Add(_privacy);
        _form.Children.Add(_problem);
        Content = _form;
        PrimaryButtonClick += OnNext;
        SecondaryButtonClick += OnBack;
        Show(0);
    }

    private static string LanguageQuestion => L.T("Would you like Glass-Rea in another language?");
    private static string AsksQuestion => L.T("Would you like Glass-Rea to ask for your feedback, or tell you what's new, now and then?");
    private static string NotesQuestion => L.T("Anything you'd like to see or change?");

    private static StackPanel Question(string text, params UIElement[] answer)
    {
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(new TextBlock { Text = text, Style = (Style)Application.Current.Resources["CardTitle"], TextWrapping = TextWrapping.Wrap });
        foreach (var a in answer) panel.Children.Add(a);
        return panel;
    }

    private bool Last => _step == _steps.Length - 1;

    /// <summary>One question at a time: Next and Back move between them, Send is on the last.</summary>
    private void Show(int step)
    {
        _step = step;
        _stepHost.Child = _steps[step];
        _stepLabel.Text = L.F("Question {0} of {1}. Skip any you like.", step + 1, _steps.Length);
        _privacy.Visibility = Last ? Visibility.Visible : Visibility.Collapsed;
        PrimaryButtonText = L.T(Last ? "Send" : "Next");
        SecondaryButtonText = step > 0 ? L.T("Back") : "";
        _problem.IsOpen = false;
        Refresh();
    }

    private bool? MoreLanguages => _choice.SelectedIndex switch { 0 => false, 1 => true, _ => null };
    private bool? MoreAsks => _asks.SelectedIndex switch { 0 => true, 1 => false, _ => null };

    private void Refresh() => IsPrimaryButtonEnabled = !Last || SurveyForm.HasAnswer(MoreLanguages, MoreAsks, _notes.Text);

    private void OnBack(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        args.Cancel = true;
        if (_step > 0) Show(_step - 1);
    }

    private void OnNext(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        if (Last) { OnSend(args); return; }
        args.Cancel = true;
        Show(_step + 1);
    }

    private async void OnSend(ContentDialogButtonClickEventArgs args)
    {
        args.Cancel = true; // the dialog stays until the answers are kept, or the person cancels
        var deferral = args.GetDeferral();
        IsPrimaryButtonEnabled = IsSecondaryButtonEnabled = false;
        _form.IsHitTestVisible = false;
        PrimaryButtonText = L.T("Sending...");
        _problem.IsOpen = false;
        try
        {
            var picked = _languages.Where(l => l.Box.IsChecked == true).Select(l => l.Id);
            var asks = MoreAsks;
            var error = await Survey.Send(MoreLanguages, picked, _otherLanguage.Text, asks, _notes.Text);
            if (error is null)
            {
                Sent = true;
                Preferences.Update(s => { s.SurveyDone = true; if (asks is not null) s.WantsAsks = asks; });
                Title = L.T("Thank you");
                Content = new TextBlock { Text = L.T("Your answers were sent. They help decide what comes next."), TextWrapping = TextWrapping.Wrap };
                PrimaryButtonText = SecondaryButtonText = "";
                CloseButtonText = L.T("Close");
                DefaultButton = ContentDialogButton.Close;
                return;
            }
            _problem.Message = error;
            _problem.IsOpen = true;
            PrimaryButtonText = L.T("Send");
            Refresh();
        }
        finally
        {
            IsSecondaryButtonEnabled = true;
            _form.IsHitTestVisible = true;
            deferral.Complete();
        }
    }
}
