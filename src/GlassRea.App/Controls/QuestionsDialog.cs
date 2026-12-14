using GlassRea.App.Support;
using GlassRea.Core.Survey;
using GlassRea.Core.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace GlassRea.App.Controls;

/// <summary>
/// A question set from the survey Worker (Core/Survey/QuestionSet.cs), one question at a time, as the survey is
/// (Controls/SurveyDialog.cs): a choice is radio buttons, choices are check boxes, text is a box. Sent only on Send
/// (Support/QuestionSets.cs); a failure keeps what was typed and says why.
/// </summary>
public sealed class QuestionsDialog : ContentDialog
{
    private readonly QuestionSet _set;
    private readonly List<Func<object?>> _answers = [];
    private readonly StackPanel[] _steps;
    private readonly InfoBar _problem = new() { Severity = InfoBarSeverity.Error, IsClosable = false };
    private readonly TextBlock _stepLabel = new();
    private readonly TextBlock _privacy = new()
    {
        TextWrapping = TextWrapping.Wrap,
        Text = L.T("Your answers are sent with this version's number, and nothing else about you or this PC."),
    };
    private readonly Border _stepHost = new();
    private readonly StackPanel _form = new() { Spacing = 16, Width = 480 }; // the same width on every step
    private int _step;

    public static async Task Open(XamlRoot root, QuestionSet set)
    {
        // A dialog opens in a popup, outside the window's theme: give it the one on screen.
        var dialog = new QuestionsDialog(set) { XamlRoot = root, RequestedTheme = Appearance.IsDark ? ElementTheme.Dark : ElementTheme.Light };
        await dialog.ShowAsync();
    }

    private QuestionsDialog(QuestionSet set)
    {
        _set = set;
        Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"];
        Title = set.Title.ToString();
        CloseButtonText = L.T("Cancel");
        DefaultButton = ContentDialogButton.Primary;
        _stepLabel.Style = _privacy.Style = (Style)Application.Current.Resources["Caption"];
        _steps = [.. set.Questions.Select(Step)];
        _form.Children.Add(_stepLabel);
        _form.Children.Add(_stepHost);
        _form.Children.Add(_privacy);
        _form.Children.Add(_problem);
        Content = _form;
        PrimaryButtonClick += OnNext;
        SecondaryButtonClick += OnBack;
        Show(0);
    }

    private StackPanel Step(SetQuestion q)
    {
        var text = q.Text.ToString();
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(new TextBlock { Text = text, Style = (Style)Application.Current.Resources["CardTitle"], TextWrapping = TextWrapping.Wrap });
        switch (q.Type)
        {
            case QuestionType.Choice:
                var radios = new RadioButtons();
                foreach (var o in q.Options) radios.Items.Add(o.Text.ToString());
                radios.SelectionChanged += (_, _) => Refresh();
                AutomationProperties.SetName(radios, text);
                panel.Children.Add(radios);
                _answers.Add(() => radios.SelectedIndex >= 0 ? q.Options[radios.SelectedIndex].Id : null);
                break;
            case QuestionType.Choices:
                var boxes = q.Options.Select(o => new CheckBox { Content = o.Text.ToString() }).ToList();
                foreach (var b in boxes) { b.Click += (_, _) => Refresh(); panel.Children.Add(b); }
                _answers.Add(() => q.Options.Where((_, i) => boxes[i].IsChecked == true).Select(o => o.Id).ToArray());
                break;
            default:
                var notes = q.Type == QuestionType.Notes;
                var box = new TextBox
                {
                    AcceptsReturn = notes,
                    TextWrapping = TextWrapping.Wrap,
                    Height = notes ? 130 : double.NaN,
                    MaxLength = notes ? SurveyForm.SetLimits.NotesMax : SurveyForm.SetLimits.TextMax,
                    PlaceholderText = L.T("Please leave out names, emails and other personal details."),
                };
                if (notes) ScrollViewer.SetVerticalScrollBarVisibility(box, ScrollBarVisibility.Auto);
                box.TextChanged += (_, _) => Refresh();
                AutomationProperties.SetName(box, text);
                panel.Children.Add(box);
                _answers.Add(() => box.Text);
                break;
        }
        return panel;
    }

    private bool Last => _step == _steps.Length - 1;

    private Dictionary<string, object> Responses() =>
        _set.Questions.Select((q, i) => (q.Id, Value: _answers[i]())).Where(a => a.Value is not null).ToDictionary(a => a.Id, a => a.Value!);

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

    private void Refresh() => IsPrimaryButtonEnabled = !Last || QuestionSet.HasAnswer(Responses());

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
            var error = await QuestionSets.Send(_set, Responses());
            if (error is null)
            {
                QuestionSets.Finish();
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
