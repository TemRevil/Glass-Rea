using GlassRea.Core.Paths;
using Microsoft.UI.Xaml;
using Windows.Services.Store;

namespace GlassRea.App.Support;

/// <summary>
/// Windows' own rating dialog for the Store copy: stars, and words if the person wants, posted to the Microsoft Store
/// without leaving the app. Every rating goes there whatever the stars (a Store rule). If the dialog can't open, the
/// Store's review page opens instead.
/// </summary>
public static class Rating
{
    /// <summary>True once a rating was posted; then nothing asks for one again.</summary>
    public static async Task<bool> Request(Window owner)
    {
        try
        {
            var store = StoreContext.GetDefault();
            // A desktop app has no window of its own for the Store to place its dialog over until it's given one.
            WinRT.Interop.InitializeWithWindow.Initialize(store, WinRT.Interop.WindowNative.GetWindowHandle(owner));
            var result = await store.RequestRateAndReviewAppAsync();
            switch (result.Status)
            {
                case StoreRateAndReviewStatus.Succeeded:
                    Preferences.Update(s => s.RatingDone = s.Rated = true);
                    return true;
                case StoreRateAndReviewStatus.CanceledByUser:
                    return false;
                default:
                    Log.Warn("Rating", $"The Store's rating dialog didn't open ({result.Status}): {result.ExtendedError?.Message}");
                    break;
            }
        }
        catch (Exception ex) { Log.Error("Rating", "The Store's rating dialog didn't open", ex); }

        try { await Windows.System.Launcher.LaunchUriAsync(new Uri($"ms-windows-store://review/?ProductId={Packaging.StoreProductId}")); }
        catch (Exception ex) { Log.Error("Rating", "Couldn't open the Store's review page", ex); }
        return false;
    }
}
