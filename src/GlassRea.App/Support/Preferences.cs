using System.Text.Json;

namespace GlassRea.App.Support;

/// <summary>What Settings > General, Notifications and About keep on this PC, for this Windows user.</summary>
public sealed class PreferencesState
{
    /// <summary>Minimizing hides the window to the tray instead of the taskbar.</summary>
    public bool MinimizeToTray { get; set; }
    /// <summary>Closing the window keeps the app in the tray. When off, closing quits it.</summary>
    public bool CloseToTray { get; set; } = true;
    /// <summary>New alerts pop up as Windows notifications. They're listed on the Alerts page either way.</summary>
    public bool ShowNotifications { get; set; } = true;
    /// <summary>
    /// The Store copy, started by Windows at sign-in, stays in the tray. (The copy setup installs keeps this in its
    /// sign-in command instead, as "--tray".)
    /// </summary>
    public bool StartHidden { get; set; } = true;
    /// <summary>Look for a newer release on GitHub once a day.</summary>
    public bool CheckForUpdates { get; set; } = true;
    /// <summary>Unix seconds of the last update check.</summary>
    public long LastUpdateCheck { get; set; }
    /// <summary>The release tag already announced in a notification, so each new version is announced once.</summary>
    public string? AnnouncedVersion { get; set; }
    /// <summary>The network the pages count (the floating bar's network switch); null for all of them.</summary>
    public long? Network { get; set; }
    /// <summary>Days the window was used on, and the last of them, for asking for a rating (Core/Rating/RatingAsk.cs).</summary>
    public int DaysUsed { get; set; }
    public DateOnly? LastUsed { get; set; }
    /// <summary>The day the rating bar last showed.</summary>
    public DateOnly? RatingAsked { get; set; }
    /// <summary>Rated through the Store's dialog, or "Don't ask again": the bar never shows again.</summary>
    public bool RatingDone { get; set; }
    /// <summary>The day the survey bar last showed, and how many times it has (Core/Survey/SurveyAsk.cs).</summary>
    public DateOnly? SurveyAsked { get; set; }
    public int SurveyAsks { get; set; }
    /// <summary>The survey was sent, or "Don't ask again": the survey bar never shows again. Send feedback stays.</summary>
    public bool SurveyDone { get; set; }
    /// <summary>
    /// The survey's second answer: would they like to be asked for feedback, or told what's new, now and then. Null until
    /// answered. News and question sets follow it; the rating bar doesn't read it.
    /// </summary>
    public bool? WantsAsks { get; set; }
    /// <summary>The last piece of news the window told, and the day it did (Core/Survey/Asks.cs <c>News</c>).</summary>
    public string? NewsSeen { get; set; }
    public DateOnly? NewsShown { get; set; }
    /// <summary>
    /// Settings > Notifications > Questions to improve Glass-Rea: look for a question set once a day and offer it
    /// (Support/QuestionSets.cs). Null until changed there, which follows the survey's answer on being asked (<see cref="WantsAsks"/>).
    /// </summary>
    public bool? QuestionsOn { get; set; }
    /// <summary>The question set on offer and where it stands here (Core/Survey/Asks.cs <c>SetState</c>).</summary>
    public string? SetId { get; set; }
    public DateOnly? SetAsked { get; set; }
    public int SetAsks { get; set; }
    public bool SetDone { get; set; }
    /// <summary>Unix seconds of the last look for a question set that got an answer from the Worker.</summary>
    public long LastSetCheck { get; set; }
    /// <summary>The language chosen in Settings > General (<c>Core/Text/L.cs</c>); null to follow Windows.</summary>
    public string? Language { get; set; }
}

public static class Preferences
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Glass-Rea", "preferences.json");

    public static PreferencesState State { get; private set; } = new();

    /// <summary>Glass-Rea may look for question sets and offer them: on unless turned off, or the survey was told No.</summary>
    public static bool QuestionsAllowed => State.QuestionsOn ?? State.WantsAsks != false;

    public static void Load()
    {
        try
        {
            if (File.Exists(FilePath)) State = JsonSerializer.Deserialize<PreferencesState>(File.ReadAllText(FilePath)) ?? new();
        }
        catch { State = new(); }
    }

    public static void Update(Action<PreferencesState> change)
    {
        change(State);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(State));
        }
        catch { /* a read-only profile keeps the choice for this run only */ }
    }
}
