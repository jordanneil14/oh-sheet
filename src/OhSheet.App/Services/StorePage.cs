namespace OhSheet.App.Services;

/// <summary>
/// The app's page in the store, for the Update button shown when the relay turns away an old version (online play
/// needs the latest app; solo play works on any version).
/// </summary>
public static class StorePage
{
    /// <summary>The relay's answer to an app that's too old to play online (RelayHub.UpdateNeeded).</summary>
    public const string UpdateNeeded = "Update Oh Sheet! to play online.";

    private const string AppId = "com.jordanneil.ohsheet";

    /// <summary>Whether this phone has a store page to open. The App Store link comes once the app is listed there.</summary>
    public static bool Available => DeviceInfo.Platform == DevicePlatform.Android;

    public static async Task OpenAsync()
    {
        try
        {
            // The Play Store app if it's there, otherwise its web page.
            if (!await Launcher.TryOpenAsync($"market://details?id={AppId}"))
                await Browser.OpenAsync($"https://play.google.com/store/apps/details?id={AppId}", BrowserLaunchMode.External);
        }
        catch (Exception e)
        {
            Console.WriteLine($"OhSheet: couldn't open the store: {e}");
        }
    }
}
