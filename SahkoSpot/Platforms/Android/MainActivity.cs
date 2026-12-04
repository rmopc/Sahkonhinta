using Android.App;
using Android.Content.PM;
using Android.OS;

namespace Sahkonhinta_App;

// Stage 1: template activity. Stage 3 replaces it with the legacy MainActivity re-based on
// MauiAppCompatActivity (SetLocale, the POST_NOTIFICATIONS request, the widget scheduler
// calls and [Activity(Label = "SähköSpot", Icon = "@mipmap/icon", ...)]).
// Note the theme: MAUI's Maui.SplashTheme derives from Maui.MainTheme.NoActionBar, which
// replaces the Xamarin-era @style/MainTheme (finding F13 — MAUI also keeps MainTheme and
// MainTheme.Base as compatibility aliases, see the addendum in IMPLEMENTATION.md).
[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
}
