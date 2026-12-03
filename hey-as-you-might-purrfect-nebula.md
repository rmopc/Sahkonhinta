# Plan: Migrate SähköSpot from Xamarin.Forms to .NET MAUI 10 (Android only)

## Context
Xamarin.Forms is end-of-life (May 2024); the app still uses Xamarin.Forms 5.0, Xamarin.Essentials 1.7 and AndroidX 2.6 on netstandard2.0. Research (Microsoft's MAUI support page) shows MAUI 10 is the only supported MAUI version (to 2027-05-11), so plan on a yearly bump. MAUI was chosen over Kotlin/Flutter because the C# services and the native Android code (widget, WorkManager, notification) carry over almost unchanged. Scope: Android only. The iOS project stays in the repo untouched but leaves the solution build. Google Play requirements are explicitly out of scope.

**Ground rules for the executing agent**
- **Do not build.** The user compiles in Visual Studio (no msbuild/dotnet build). Work in small commits, one per stage, and stop at each "USER CHECK" for the user to build and test on the SM-A576B.
- Work on a new branch `maui-migration`. Old Xamarin projects stay untouched and buildable until Stage 7.
- Use `git mv` when moving files so history survives. Name the new project with ASCII only (`SahkoSpot`); the old folders contain `ä`.
- Android JDK 17 and the device setup are in the user's memory notes (build-environment and debugging).

## Facts about the current code (verified)
- Shared project `Sähköhinta App/Sähköhinta App/`: `App.xaml(.cs)`, `MainPage.xaml(.cs)` (uses `Frame`, `ListView`, `Device.BeginInvokeOnMainThread`, `Xamarin.Essentials.Preferences`, and `android:TabbedPage.ToolbarPlacement` on line 6 of the XAML), `Price.cs`, `DateExtension.cs`, `Services/PriceDataService.cs` (no Xamarin usage except a comment about `AndroidClientHandler`), `Fonts/*.ttf`, and `AssemblyInfo.cs` with six `ExportFont` aliases.
- Android project: `MainActivity.cs` (sets fi-FI culture, requests POST_NOTIFICATIONS, schedules work), `WidgetUpdateService.cs` (WorkManager `Worker`, scheduler, `BootReceiver`), `PriceWidgetProvider.cs` (receiver with stable `Name = "com.sahkonhinta.widget.PriceWidgetProvider"`; reads `Xamarin.Essentials.Preferences` at lines ~301-302), `NotificationHelper.cs`, `Resources/` (layouts, drawables, `xml/widget_info.xml`, values, mipmaps), `Properties/AndroidManifest.xml` (package `com.companyname.s_hk_hinta_app`, minSdk 31, targetSdk 34, 4 permissions). Native code uses `using Resource = global::Sähköhinta_App.Droid.Resource;`.

## Main risks and how the plan handles them
1. **User settings lost (TaxPercentage, SpotProvision).** Xamarin.Essentials stores them in SharedPreferences file `<package>.xamarinessentials`; MAUI uses a different file. Fix: a small shared `SettingsStore` helper (used by MainPage and the widget) that reads the MAUI container first and, if the key is missing, falls back to `Preferences.Get(key, default, sharedName: AppInfo.PackageName + ".xamarinessentials")` and copies the value across.
2. **Widget/launcher breaks after upgrade.** Keep `ApplicationId = com.companyname.s_hk_hinta_app` and the receiver `Name = ...PriceWidgetProvider` unchanged; use a higher `ApplicationVersion` than the old `versionCode 1`.
3. **Behaviour changes from a new target SDK.** Keep `targetSdkVersion=34` and `minSdk 31` in the manifest (`SupportedOSPlatformVersion=31`). Targeting 35+ forces edge-to-edge and changes foreground-service rules. Raising it is a separate later task.
4. **Release-build breakage from trimming.** Leave the default Release settings (framework-only trimming); do not enable full trimming or AOT. Newtonsoft.Json uses reflection.
5. **fi-FI formatting / JSON dates.** Keep the culture setup and `DateParseHandling.None` in `PriceDataService` exactly as is (see the JToken/fi-FI memory note).
6. **Handler/TLS.** The old csproj sets `AndroidHttpClientHandlerType=Xamarin.Android.Net.AndroidClientHandler`. Drop that property; .NET Android's default `AndroidMessageHandler` is also native. Update the explanatory comment in `PriceDataService.cs`.

## Stages

**Stage 0 — Prep.** Create branch. Leave `UpgradeLog*.htm` and the stale `obj/Debug/net10.0-android` folder alone (ignored, from an earlier attempt; do not reuse). Record baseline by having the user note the app's current look (existing screenshots in repo root) and widget/notification behaviour.

**Stage 1 — Skeleton.** Add `SahkoSpot/SahkoSpot.csproj` to the solution: `net10.0-android`, `UseMaui=true`, `SingleProject=true`, `OutputType=Exe`, `ApplicationId=com.companyname.s_hk_hinta_app`, `ApplicationVersion=2`, `SupportedOSPlatformVersion=31`, `ImplicitUsings=disable` (match existing code), `Nullable=disable`. Packages: `Newtonsoft.Json` (latest 13.x), `Xamarin.AndroidX.Work.Runtime` (current stable; add the Guava/ListenableFuture package only if the build complains). Add `MauiProgram.cs` (`UseMauiApp<App>()`, `ConfigureFonts` with the exact six aliases from `AssemblyInfo.cs`: SpaceGrotesk, SpaceGroteskSemiBold, SpaceGroteskBold, Inter, InterSemiBold, InterBold), `Platforms/Android/MainApplication.cs`, and an empty-page `App`. USER CHECK: app launches on device.

**Stage 2 — Shared logic.** `git mv` `Price.cs`, `DateExtension.cs`, `Services/PriceDataService.cs` into `SahkoSpot/` keeping namespaces (`Sahkonhinta_App...`). Add `SettingsStore` (risk 1). No behaviour edits.

**Stage 3 — UI.** Move `App.xaml(.cs)`, `MainPage.xaml(.cs)`, fonts (to `Resources/Fonts`, auto-registered with `MauiFont`). Mechanical changes only:
- Namespaces `Xamarin.Forms` → `Microsoft.Maui.Controls`; XAML default xmlns → `http://schemas.microsoft.com/dotnet/2021/maui`.
- `Device.BeginInvokeOnMainThread` → `MainThread.BeginInvokeOnMainThread`; `using Xamarin.Essentials` → `Microsoft.Maui.Storage`, with `Preferences` calls routed through `SettingsStore` (reads) and `Preferences.Set` (writes).
- **Keep `Frame` and `ListView`** (obsolete warnings only) so the look does not change; swapping them for `Border`/`CollectionView` is a later optional task.
- `android:TabbedPage.ToolbarPlacement`: change the xmlns to `Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific;assembly=Microsoft.Maui.Controls`; if it still doesn't compile, remove it (MAUI Android tabs are bottom-placed by default).
- Delete `AssemblyInfo.cs` `ExportFont` lines (replaced by `ConfigureFonts`).
USER CHECK: main page renders like the screenshots (fonts, card gradients, tomorrow button, chart bars, settings tab).

**Stage 4 — Android native.** Move into `SahkoSpot/Platforms/Android/`: `PriceWidgetProvider.cs`, `NotificationHelper.cs`, `WidgetUpdateService.cs`, and `Resources/` (layout, drawable, xml, values, mipmap; skip `Resource.designer.cs`). Replace `MainActivity` base class with `MauiAppCompatActivity`; keep the `[Activity]` attribute, `SetLocale()` (also set `CultureInfo.DefaultThreadCurrentCulture/UICulture`), notification permission request, and the two `WidgetUpdateScheduler` calls. Remove `Xamarin.Essentials.Platform.Init/OnRequestPermissionsResult` (MAUI handles it). Widget provider: swap `Xamarin.Essentials.Preferences` for `SettingsStore`. Fix the `using Resource = ...` alias to the new project's namespace. Merge the manifest (same permissions, minSdk 31, targetSdk 34, MAUI's `Platforms/Android/AndroidManifest.xml`). Optional: pin the old launcher activity `Name` using the generated name from the old `obj/.../AndroidManifest.xml` so the home-screen icon survives an in-place upgrade.
USER CHECK: widget adds and updates, notification and status-bar price show, WorkManager still refreshes after the app is closed.

**Stage 5 — Upgrade test (most important).** With the old Xamarin build installed and settings changed (e.g. VAT 25.5%, a spot margin), install the MAUI build over it. Expect: settings preserved, existing widget keeps working, no crash on first launch.

**Stage 6 — Release build.** User runs a Release build on device (trimming risk 4): price fetch, JSON parse, 15-min toggle, widget, notification.

**Stage 7 — Cleanup (only after user confirms parity).** Remove old Android and shared projects from the solution and delete them; leave the iOS project folder in the repo but out of the solution; update `CLAUDE.md` (Technology Stack, Build, and Common Commands sections now mention Xamarin) and the memory note about the pending EmbeddedResource font check (now resolved by `MauiFont`).

## Verification checklist (user, on device)
Prices today/tomorrow correct with comma decimals; VAT/margin changes recalculate and persist after restart; hourly/15-min toggle and chart; widget updates on the hour and after reboot; notification present with permission granted; no `Resource`/`Preferences` exceptions in the log; Release build behaves the same as Debug.
