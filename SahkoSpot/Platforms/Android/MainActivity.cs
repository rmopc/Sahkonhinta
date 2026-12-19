using System;
using System.Globalization;
using System.Threading;
using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Runtime;

namespace Sahkonhinta_App.Droid
{
    // Stage 3: this is the legacy MainActivity with the Xamarin.Forms base class swapped for
    // Microsoft.Maui.MauiAppCompatActivity (verified location: dotnet/maui 9.0.111
    // src/Core/src/Platform/Android/MauiAppCompatActivity.cs, `namespace Microsoft.Maui`).
    // It is the MAUI equivalent of
    // FormsAppCompatActivity: it does the MAUI host init that Forms.Init used to do, so the
    // Forms.Init + Xamarin.Essentials.Platform.Init calls are gone). Everything else - the
    // [Activity] attributes, the permission flow, the widget scheduling and SetLocale - is kept
    // byte-for-byte.
    //
    // Java wrapper names do change, and that is harmless: the crc64<hash> prefix .NET for Android
    // generates for [Application]/[Activity]/[BroadcastReceiver] classes that have no explicit
    // Name= is derived from the *assembly* name, which here is SahkoSpot instead of the legacy
    // Sahkonhinta_App.Android. The manifest is regenerated with the new names, so the upgrade
    // install stays consistent. The one component whose Java name must never change is the widget
    // provider, because AppWidgetManager stores the provider component in the placed-widget
    // record - that is why PriceWidgetProvider carries
    // Name="com.sahkonhinta.widget.PriceWidgetProvider".
    //
    // Theme note: MainActivity stays on "@style/MainTheme" (the legacy theme, see
    // Platforms/Android/Resources/values/styles.xml). The MAUI template's
    // "@style/Maui.SplashTheme" is deliberately NOT used: it would add a splash window this app
    // never had, and it is only safe when a MauiSplashScreen is configured.
    [Activity(Label = "SähköSpot", Icon = "@mipmap/icon", Theme = "@style/MainTheme", MainLauncher = true, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize )]
    public class MainActivity : global::Microsoft.Maui.MauiAppCompatActivity
    {
        private const int NotificationPermissionRequestCode = 1001;

        protected override void OnCreate(Bundle savedInstanceState)
        {
            // Stage 3: SetLocale() runs before base.OnCreate. MauiAppCompatActivity builds the
            // MAUI host inside base.OnCreate, so cultures set afterwards would not apply to the
            // first measure/parse pass. Legacy behaviour (fi-FI on the UI thread only) is kept:
            // this deliberately does NOT touch CultureInfo.DefaultThreadCurrentCulture, because
            // the WorkManager worker runs in this same process and its widget number formatting
            // must keep following the device locale exactly as it did before.
            this.SetLocale();

            base.OnCreate(savedInstanceState);

            // Stage 3: the legacy `LoadApplication(new App())` is gone - MauiAppCompatActivity
            // has no LoadApplication method (verified: the string does not exist in
            // Microsoft.Maui.dll 9.0.111). Its OnCreate builds the window from
            // IPlatformApplication.Current.Application, i.e. the MauiApp that
            // MauiProgram.CreateMauiApp() produces via MainApplication.

            RequestNotificationPermission();

            WidgetUpdateScheduler.ScheduleWidgetUpdates(this);
            WidgetUpdateScheduler.TriggerImmediateUpdate(this, forceRefresh: true);
        }

        public override void OnRequestPermissionsResult(int requestCode, string[] permissions, [GeneratedEnum] Android.Content.PM.Permission[] grantResults)
        {
            // Stage 3: the Xamarin.Essentials.Platform.OnRequestPermissionsResult call is gone.
            // MAUI routes platform permission results through its own lifecycle events
            // (MauiAppCompatActivity does this), and nothing in this app uses an Essentials
            // permission API. The hand-rolled POST_NOTIFICATIONS flow below is unchanged.
            if (requestCode == NotificationPermissionRequestCode)
            {
                if (grantResults.Length > 0 && grantResults[0] == Permission.Granted)
                {
                    WidgetUpdateScheduler.TriggerImmediateUpdate(this);
                }

                return;
            }

            base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        }

        void SetLocale()
        {

            CultureInfo ci = new CultureInfo("fi-FI");

            Thread.CurrentThread.CurrentCulture = ci;
            Thread.CurrentThread.CurrentUICulture = ci;

            Console.WriteLine("CurrentCulture set: " + ci.Name);
        }

        private void RequestNotificationPermission()
        {
            // Stage 4 (plan D2/F6): this hand-rolled request is kept instead of MAUI's
            // Permissions.Connectivity/Permissions.PostNotifications API on purpose - behaviour
            // parity with the shipped build. The legacy code asks once, on every cold start, with
            // request code 1001, and re-triggers a widget update when the grant arrives; MAUI's
            // Permissions.RequestAsync would add its own "should we show rationale" logic and a
            // Task-based flow for the same one permission. Stage 1's diagnostic page already read
            // the grant through Permissions.CheckStatusAsync<Permissions.PostNotifications>(), so
            // the OS-side state is known to agree with this flow.
<<<<<<< HEAD
            // CA1416 (build 2026-12-19): the analyzer only recognizes OperatingSystem /
            // RuntimeInformation version guards, not Build.VERSION.SdkInt comparisons, so the
            // legacy early-return form ("below Tiramisu = API 33, return") was flagged as a
            // call site reachable on minSdk 31. Rewritten as the OperatingSystem gate the
            // analyzer understands - same condition, same behavior, API 33+ only as before.
            if (OperatingSystem.IsAndroidVersionAtLeast(33))
=======
            // CA1416: the platform-compatibility analyzer only recognises
            // OperatingSystem.IsAndroidVersionAtLeast as a runtime version guard - it
            // does not understand a hand-written Build.VERSION.SdkInt check - so the
            // guard is written in the form the analyzer can follow. Identical
            // semantics: Tiramisu is API 33, POST_NOTIFICATIONS only exists from 33
            // on, and below that the request is skipped exactly as before.
            // The level is the int literal 33, NOT BuildVersionCodes.Tiramisu: the
            // .NET 9 guard takes an int and an enum constant does not convert
            // implicitly (CS1503 in the fb2196e build). The literal is the form the
            // CA1416 docs and the MAUI sources themselves use
            // (IsAndroidVersionAtLeast(24)/(29)), so analyzer recognition is not in
            // doubt - a (int) cast would compile but its constant-folding by the
            // analyzer is unverified (IMPLEMENTATION.md H24 addendum).
            if (!OperatingSystem.IsAndroidVersionAtLeast(33)) // BuildVersionCodes.Tiramisu
                return;

            if (CheckSelfPermission(Android.Manifest.Permission.PostNotifications) != Permission.Granted)
>>>>>>> 8d7c980ab5439eda03c88779f43dd9d93ac02a51
            {
                if (CheckSelfPermission(Android.Manifest.Permission.PostNotifications) != Permission.Granted)
                {
                    RequestPermissions(new[] { Android.Manifest.Permission.PostNotifications }, NotificationPermissionRequestCode);
                }
            }
        }
    }
}
