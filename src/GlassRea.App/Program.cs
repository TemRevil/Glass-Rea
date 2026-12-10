using System.Globalization;
using System.IO.Pipes;
using GlassRea.Core.Paths;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace GlassRea.App;

/// <summary>
/// Single instance: a second launch asks the running copy to show its window, then exits before any XAML starts.
/// "--tray" (used at sign-in) starts without opening the window.
/// </summary>
public static class Program
{
    public const string InstanceName = "GlassRea-App";
    private static Mutex? _single;

    /// <summary>The Store copy, started by Windows at sign-in (its startup task).</summary>
    public static bool StartedAtSignIn { get; private set; }

    /// <summary>Windows' display language, read before the app's own culture replaces it.</summary>
    public static string WindowsLanguage { get; private set; } = "";

    /// <summary>Lets go of the single-instance hold, so the copy a restart opens isn't sent away as a second one.</summary>
    public static void LetAnotherStart()
    {
        try { _single?.ReleaseMutex(); } catch (ApplicationException) { }
        _single?.Dispose();
        _single = null;
    }

    [STAThread]
    private static void Main(string[] args)
    {
        WindowsLanguage = CultureInfo.CurrentUICulture.Name;
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

        _single = new Mutex(true, InstanceName, out var first);
        if (!first)
        {
            try { using var c = new NamedPipeClientStream(".", InstanceName, PipeDirection.Out); c.Connect(800); c.WriteByte(1); }
            catch { /* the other copy is still starting */ }
            return;
        }

        WinRT.ComWrappersSupport.InitializeComWrappers();
        if (Packaging.IsPackaged)
            StartedAtSignIn = Microsoft.Windows.AppLifecycle.AppInstance.GetCurrent().GetActivatedEventArgs().Kind
                is Microsoft.Windows.AppLifecycle.ExtendedActivationKind.StartupTask;
        Application.Start(p =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            _ = new App(startInTray: args.Contains("--tray"));
        });
        GC.KeepAlive(_single);
    }
}
