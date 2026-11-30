using Android.App;
using Android.Content.PM;
using Android.OS;

namespace OhSheet.App;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    // When Android recreates the activity (after the app was killed in the background, or reinstalled while open),
    // restoring MAUI's saved fragments crashes with "No view found for id ... NavigationRootManager_ElementBasedFragment".
    // Starting fresh avoids that; the solo game lives in the app's own save file and resumes from there.
    protected override void OnCreate(Bundle? savedInstanceState) => base.OnCreate(null);
}
