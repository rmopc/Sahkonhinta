# SähköSpot — MAUI migration ground rules

Working notes for agents in this repo. The full staged plan is in
[IMPLEMENTATION.md](IMPLEMENTATION.md); the background/rationale is in
[hey-as-you-might-purrfect-nebula.md](hey-as-you-might-purrfect-nebula.md).
Stage 1's deviations from that plan are recorded in
[IMPLEMENTATION.md → Part H](IMPLEMENTATION.md).

## What this repo is

SähköSpot: an Android electricity spot-price app.

- `Sähköhinta App/Sähköhinta App/` — Xamarin.Forms 5 shared project (netstandard2.0). Namespace in C#: `Sahkonhinta_App`.
- `Sähköhinta App/Sähköhinta App.Android/` — Xamarin.Android host + home-screen app widget + WorkManager scheduler + notification.
- `Sähköhinta App/Sähköhinta App.iOS/` — abandoned since 2022, out of scope, stays in the repo but not in the solution build.
- `SahkoSpot/` — the new .NET MAUI project (Android only, currently `net9.0-android35.0`). Folder name is ASCII on purpose: several Android/Java tooling steps fail on non-ASCII paths. The C# root namespace stays `Sahkonhinta_App` so the legacy XAML `x:Class` values survive the move.

Migration runs on branch `maui-migration`. `master` keeps the last working Xamarin build.

## Where the migration stands

- Stage 0 (branch) and Stage 1 (MAUI scaffold + solution wiring) are committed.
- Stages 2, 3, 4 and 5 are committed too (`stage-2` … `stage-5`). What is left is the on-device
  verification (Part F), then Stage 6 (Release/Play parity) and Stage 7 (legacy removal).
- Everything through Stage 5 runs on **MAUI 9 / targetSdk 35**, because that is what this machine can
  build. The **MAUI 10 / API 36 bump is its own stage** (Stage 5b) and is a **release blocker**, not an
  optional improvement — see the Play note below and IMPLEMENTATION.md **H11**.
- The MAUI 10 upgrade is *not* only `<TargetFramework>net10.0-android36.0</TargetFramework>` in
  `SahkoSpot/SahkoSpot.csproj` plus the workload/platform installs: MAUI 10 changes the window /
  safe-area handling and makes `ListView` obsolete. Read H11 before touching the TFM.

## Hard ground rules

1. **The agent never builds.** No `msbuild`, no `dotnet build`, no restore-as-a-substitute-for-building. The developer compiles and deploys in Visual Studio and pastes errors back.
2. **One commit per stage.** Commit message `stage-N: <short description>`.
3. **Stop at each USER CHECK** in IMPLEMENTATION.md and hand back to the developer.
4. **Use `git mv`** for file moves (file names contain Finnish characters).
5. **The legacy Xamarin projects stay untouched and buildable until Stage 7.**
6. Never "fix" the old project files as a side effect — `packages.config`, the `Xamarin.Forms` and `Xamarin.Essentials` 1.7.0 pins and the AndroidX pins in `Sahkonhinta App.Android.csproj` must not be bumped or removed.
7. Google Play console work (target-API compliance, rollouts) is **out of scope**; only make the build capable of it.

**2026-12-19 exception (user-approved, scoped):** for the four legacy-tree warning lines — the shared-project
`CS4014`, `MSB3277` and the two `NU1608`s — the user explicitly allowed minimal legacy edits: a source fix in
legacy `MainPage.xaml.cs` (`async void` + `await`) and a suppression `PropertyGroup` (`NoWarn` +
`MSBuildWarningsAsMessages`) in `Sahkonhinta App.Android.csproj`. Rules 5-6 otherwise still hold: no package
pin was bumped, removed or added, and the legacy tree stays buildable. Full record: IMPLEMENTATION.md
build-outcome census, 2026-12-19 bullet, item (f).

## IDs and data that must never change

These are what keep settings, the placed home-screen widget and the update path intact.

| Thing | Value |
|---|---|
| Package/applicationId | `com.companyname.s_hk_hinta_app` |
| Widget receiver | `com.sahkonhinta.widget.PriceWidgetProvider` |
| Widget cache prefs | `SahkoHintaWidgetPrefs` (keys `widget_data`, `widget_updated`) |
| Widget scheduler worker | `com.sahkonhinta.widget.WidgetUpdateWorker` |
| Notification channel | `sahko_price_channel`, id `0xA11CE` |
| User settings | keys `TaxPercentage`, `SpotProvision` in the *default* SharedPreferences file, i.e. `com.companyname.s_hk_hinta_app_preferences.xml` |
| `versionCode` | 1 → 2 (must go up; do not bump it again later) |

Identity and versioning now live **only** as MSBuild properties in `SahkoSpot.csproj`
(`ApplicationId`, `ApplicationTitle`, `ApplicationVersion`, `ApplicationDisplayVersion`),
not in `AndroidManifest.xml` — the Android SDK targets map them to
`_AndroidPackage` / `_ApplicationLabel` / `_AndroidVersionCode` / `_AndroidVersionName`,
and hand-writing `package`/`versionCode` in the manifest is an error (F5/XA4211).

## Toolchain reality (re-verified on this machine, 2026-12-04)

- Visual Studio 2022 Professional **17.14.37906.3**; `.NET SDK 9.0.321` (the old 8.0.204 was removed by the update).
- Workloads: **`maui-windows 9.0.111`** and **`android 35.0.78`** → this machine builds **.NET MAUI 9**, i.e. `net9.0-android35.0`. MAUI 10 / `net10.0-android` is **not** installable here yet: the workload manifest bands stop at `9.0.100`, `dotnet workload install` fails offline (`NETDL001` 403, `NU1303`), and `dotnet new maui --framework net10.0` reports `NU1103`.
- Android SDK at `C:\Program Files (x86)\Android\android-sdk`: platforms **android-31…35**, build-tools **32.0.0 + 35.0.0**, `cmdline-tools` 7.0 + 12.0, `platform-tools/adb`. **No `platforms;android-36` and no 36.x build-tools** — `net10.0-android` would fail with `XA5207` until they are installed (`sdkmanager "platforms;android-36" "build-tools;36.0.0"`).
- JDK **17.0.14** at `C:\Program Files (x86)\Android\openjdk\jdk-17.0.14`. `ANDROID_HOME`/`JAVA_HOME` are unset; VS supplies them, plain CLI builds would need them.
- The agent's shell is **not elevated**, so installs need the developer to accept UAC prompts.
- Re-check after any VS update: `dotnet --list-sdks`, `dotnet workload list`, and that the platform + build-tools band matches the TFM.

## Why MAUI 9 is only a way-station

- **Google Play has required target API 36 for new apps and updates since 2026-08-31** (extension requests closed 2026-11-01). Targeting API 35 keeps an existing listing *available* but you cannot publish an *update* with it — so the MAUI 10 / API 36 step must land before Stage 6 (Release/Play).
- **.NET 8 and .NET 9 both went EOL 2026-11-10**; .NET 10 LTS runs to 2028-11-14.
- VS 2022 17.12+ can build `net10.0-android` with a non-fatal `Net10NotCompatibleWithVS17` warning, but VS 2026 is the supported IDE for MAUI 10.
- Two MAUI 10 behaviour changes that are **not** the TFM line (source-checked at dotnet/maui tags `9.0.111` and `10.0.130`; full record in IMPLEMENTATION.md H11): MAUI 10's `MauiAppCompatActivity.OnCreate` calls `WindowCompat.SetDecorFitsSystemWindows(Window, false)` unconditionally and its Core resources have **no `values-v35` folder at all**, so the MAUI 9 `windowOptOutEdgeToEdgeEnforcement` theme route is gone — the Aurora layout can sit under the status bar / gesture pill at 10, and the answer is `Page.SafeAreaEdges`, not a theme item. And `ListView` gains `[Obsolete]` in 10.0.130 (it has none in 9.0.111), so the two `ListView`s in `MainPage.xaml` start warning CS0618 after the bump. What does **not** change: `Preferences` still writes a `double` as an `InvariantCulture` string in `PreferenceManager.GetDefaultSharedPreferences()`, so settings continuity survives the bump.

## File-tool note (corrected 2026-12-04)

The 2026-12-03 note below is **obsolete**: `write`/`edit` now work on paths containing `ä`, and were used directly in this repo during Stage 1.

> Old workaround (no longer needed): write to `C:\Users\ronie\AppData\Local\Temp\opencode\<name>` and `Copy-Item` it into place, verifying with `git diff`.

## Verification commands (Part F of the plan)

`part-f-checks.ps1` in the repo root runs these probes (read-only unless `-Trigger`) and does the Stage 5b settings before/after diff with `-Snapshot` / `-CompareSnapshot`. The raw commands, for reference:

`adb` and `aapt` (from the Android SDK build-tools) read the *merged* manifest of the built APK:

```powershell
adb shell run-as com.companyname.s_hk_hinta_app ls shared_prefs
adb shell pm list packages | Select-String sahkonhinta
adb shell dumpsys package com.companyname.s_hk_hinta_app | Select-String -Pattern "versionCode|targetSdk"
adb shell am broadcast -a android.appwidget.action.APPWIDGET_UPDATE -n com.companyname.s_hk_hinta_app/com.sahkonhinta.widget.PriceWidgetProvider
& "<sdk>\build-tools\35.0.0\aapt.exe" dump xmltree SahkoSpot\bin\Debug\net9.0-android35.0\*-Signed.apk --file AndroidManifest.xml
```

## Known gotchas already found

- `MainPage.xaml` uses `android:TabbedPage.ToolbarPlacement="Bottom"`: the current app has a **bottom** tab bar, not a top one. MAUI's `TabbedPage` still honours that platform-specific attribute, so no Shell conversion is needed — and `TabbedPage` **throws** if Shell is active, so `AppShell` must be deleted when `MainPage` is ported.
- `PriceDataService`'s shared `HttpClient` relies on `AndroidHttpClientHandlerType` in the legacy Android csproj; that property is not supported in current .NET for Android — the MAUI project keeps native TLS via the default `UseNativeHttpHandler` (and the code comment must be updated).
- `styles.xml`'s `MainTheme` inherited `MainTheme.Base`, which only exists in Xamarin.Android. Stage 3 merged the two: `Platforms\Android\Resources\values\styles.xml` now carries the merged theme and `MainActivity`/`<application>` keep `@style/MainTheme` (not `@style/Maui.SplashTheme` — this app deliberately has no MAUI splash window). If VS ever reports `Resource.Styles`/theme errors, the merge is the first thing to look at, not the TFM.
- Xamarin.Essentials 1.7.x and MAUI's `Preferences` both use `PreferenceManager.GetDefaultSharedPreferences()`, so settings continuity is expected — but only `TaxPercentage` and `SpotProvision` are at stake. MAUI 9 exposes only **static** `Preferences.Get/Set/ContainsKey` (there is no `Preferences.Default`); the planned `SettingsStore` wrapper is where any difference gets absorbed. **Storage type (source-verified in both, IMPLEMENTATION.md F29): a `double` is a string written with `InvariantCulture` (`PutString`/`GetString`), never `PutFloat`** — so `shared_prefs/com.companyname.s_hk_hinta_app_preferences.xml` shows `<string name="TaxPercentage">1.23</string>`, and the fi-FI locale cannot change a stored value, only UI parsing.
- Xamarin.Forms' platform-specific namespace URI `http://schemas.xamarin.com/xaml/android` does **not** exist in MAUI 9 (no `XmlnsDefinition` for it, no such string in any assembly). The MAUI form is `xmlns:android="clr-namespace:Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific;assembly=Microsoft.Maui.Controls"`; `MainPage.xaml` already uses it, which is why `android:TabbedPage.ToolbarPlacement="Bottom"` still works (IMPLEMENTATION.md F30).
- `Xamarin.Forms.Rectangle` → `Microsoft.Maui.Graphics.Rect`, and `new Color(c.R,c.G,c.B,a)` → `c.WithAlpha(a)`: MAUI's `Color` has no `R/G/B/A` members and its 4-arg ctor takes `float`s (chart code in `MainPage.xaml.cs`, IMPLEMENTATION.md F28).
- `Frame` was `[Obsolete]` in **MAUI 9** and the 11 `Frame` sites in `MainPage.xaml` were converted to `Border` on 2026-12-10, after the on-device parity check (H14 mapping: `BorderColor`→`Stroke`, `CornerRadius`→`StrokeShape`/`RoundRectangle`, `HasShadow` dropped; `BackgroundColor` lives on `VisualElement`). The deprecated StackLayout expansion options (`FillAndExpand`/`EndAndExpand`) went the same day. `ListView` still has **no** obsolete attribute at 9 and gains it at MAUI 10 — the `CollectionView` conversion still waits for Stage 5b+, and `0618` is still never silenced (H14/H23).
- The repo's **outer** folder must be ASCII too: `aapt2` cannot resolve a non-ASCII `-A` assets path and dies with APT2264/2265 at packaging (dotnet/android#6925, unfixed upstream; not an SDK version issue on this machine). The inner `SahkoSpot` folder is ASCII for exactly this reason; clone anywhere on an ASCII path, H23.
- Because the package id is unchanged, MAUI builds are **upgrade installs** of the Play build. Debug-keystore vs Play App Signing gives `INSTALL_FAILED_UPDATE_INCOMPATIBLE`, and clearing app data wipes settings before they can be proven preserved.
- `WidgetUpdateWorker` is the only id in the table above that is **not** pinned in either tree (no `[Register]`/`Name=`), so its Java name is the md5 callable-wrapper name derived from the assembly name — which changes here (`Sahkonhinta_App.Android` → `SahkoSpot`). A persisted WorkManager/JobScheduler job can survive the upgrade install naming the old class, which can stop the 15-minute widget refresh. Check it with `part-f-checks.ps1` probe 3c before touching the code (IMPLEMENTATION.md H18).
- The MAUI 9 template puts theme/icon/splash resources under `Resources/` (`MauiIcon`, `MauiSplashScreen`, `@mipmap/appicon`). Stage 3 removed those template items (`AppIcon`/`Splash` items and the `MauiIcon`/`MauiSplashScreen` properties) and moved the legacy artwork into `Platforms\Android\Resources`: launcher identity is `mipmap-anydpi-v26\icon.xml` + `icon_round.xml` over `@mipmap/icon` (+ `launcher_foreground`), and `[Activity(Icon = "@mipmap/icon")]` on `MainActivity`. Do not re-add a `MauiIcon`/`MauiSplashScreen` — two launcher icons is the classic way to get a mismatched icon or an unwanted splash. No Resizetizer properties are needed either: the legacy artwork is already density-specific PNGs (`mipmap-hdpi` … `mipmap-xxxhdpi`), consumed as plain `AndroidResource` items, not SVG sources to rasterise.
- Xamarin.Forms 5 defaults `Grid.RowSpacing`/`ColumnSpacing` and `StackLayout.Spacing` to **6**; MAUI 9 defaults both to **0** (source read at XF 5.0.0 and MAUI 9.0.111). The Aurora page was copied verbatim, so five containers silently lost their gaps — Stage 2-fix pins `ColumnSpacing="6"` (`MainPage.xaml` L174, L291, L313, L374) and `Spacing="6"` (L281). Do not delete those attributes as "redundant"; `part-f-checks.ps1` probe S greps for them. Full table and the list of checked-and-unchanged defaults: IMPLEMENTATION.md H22.
- `part-f-checks.ps1` must not cold-start the `adb` daemon through a redirected/piped call, and `Start-Process` must not redirect or `-Wait` on `adb`: the long-lived daemon keeps whatever std handles the first `adb` client inherited, so the PowerShell reader never sees EOF and the script prints its whole report while the calling process sits there for hours (killing `adb.exe` is what releases it — measured 2026-12-05). The script now warms the daemon with `Start-Process adb start-server -WindowStyle Hidden` (no `-Wait`, no redirection) and skips probes 1-6 with a message when probe 0 finds no device — `adb logcat` otherwise waits for a device forever. Whole no-device run on a cold daemon: 3.8 s.
- MAUI 9 moved `AbsoluteLayoutFlags` out of the page-types namespace: XF had `Xamarin.Forms.AbsoluteLayoutFlags`, MAUI has `Microsoft.Maui.Layouts.AbsoluteLayoutFlags` (in `Microsoft.Maui.dll`), and `Microsoft.Maui.Layouts` is **not** one of the Globs.props implicit global usings. The seven `SetLayoutFlags(..., AbsoluteLayoutFlags.None)` calls in `MainPage.xaml.cs` needed an explicit `using Microsoft.Maui.Layouts;` (2026-12-08, after CS0103 × 7). Port lesson: dropping `using Xamarin.Forms;` silently unresolves any XF type MAUI parked in a non-global namespace — when a "the global usings cover it" assumption meets CS0103, check the type's real namespace in the assembly metadata before guessing.
