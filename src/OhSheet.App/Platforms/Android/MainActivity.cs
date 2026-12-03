using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using OhSheet.App.Services;

namespace OhSheet.App;

// SingleTop: an invite link tapped while the app is open comes to this activity (OnNewIntent) instead of opening a
// second copy of the app.
[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
// Invite links: the invite web page opens ohsheet://join/ABCD (see OhSheet.Rooms.InviteLink).
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable], DataScheme = "ohsheet", DataHost = "join")]
public class MainActivity : MauiAppCompatActivity
{
    // When Android recreates the activity (after the app was killed in the background, or reinstalled while open),
    // restoring MAUI's saved fragments crashes with "No view found for id ... NavigationRootManager_ElementBasedFragment".
    // Starting fresh avoids that; the solo game lives in the app's own save file and resumes from there.
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(null);
        OpenInvite(Intent);
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        OpenInvite(intent);
    }

    private static void OpenInvite(Intent? intent)
    {
        if (intent?.Action == Intent.ActionView)
            IPlatformApplication.Current?.Services.GetService<Invites>()?.Open(intent.DataString);
    }
}
