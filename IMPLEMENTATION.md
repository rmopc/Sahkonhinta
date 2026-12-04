# IMPLEMENTATION.md — SähköSpot: Xamarin.Forms → .NET MAUI 10 (Android only)

Companion to `hey-as-you-might-purrfect-nebula.md`. That file is the *why*; this file is the *what, where and in which order*. No code has been changed yet — this document is the only new file.

Legend used below: **➕** new file · **✏️** edit · **🔀** `git mv` (history preserved) · **➖** not migrated / deleted · **⚠️** risk · **🔎** verified fact.

---

## Part A — Findings that change the plan

These are things I verified in the code or in the upstream sources. Several of them contradict or extend the plan; each one says what to do about it.

### F1 🔎 Risk 1 (settings lost) is almost certainly a non-issue — but it needs a different test rig

The plan says Xamarin.Essentials stores settings in a SharedPreferences file `<package>.xamarinessentials` and MAUI uses a different file. That premise looks wrong: both implementations resolve the *default* container the same way.

- Xamarin.Essentials 1.7/1.8 `Preferences.android.cs` → `GetSharedPreferences(null)` → `PreferenceManager.GetDefaultSharedPreferences(Application.Context)`
- .NET MAUI `src/Essentials/src/Preferences/Preferences.android.cs` → identical code, same `PreferenceManager.GetDefaultSharedPreferences(Application.Context)` call

`GetDefaultSharedPreferences` resolves to `<package>_preferences`. Because the migration keeps `ApplicationId = com.companyname.s_hk_hinta_app`, **`TaxPercentage` and `SpotProvision` stay in exactly the same file**, and both APIs store a `double` as an invariant-culture *string*, so the on-disk form is compatible too.

What to do: keep the `SettingsStore` fallback anyway (8 lines, a no-op if the container does not exist — `GetSharedPreferences` on a missing file just returns an empty container). But do **not** treat risk 1 as the main threat; the real threat is F2.

Also worth stating plainly: the whole blast radius of risk 1 is **two numbers**, both visible in ASETUKSET. Write them down before Stage 1 and the risk is effectively gone.

### F2 ⚠️ The biggest practical risk is not in the plan: the new app *replaces* the installed one

Old and new share the package id, so the MAUI build is an **upgrade install**, not a side-by-side install. Two consequences the plan does not cover:

1. From Stage 1 onward the device no longer runs the Xamarin build — there is nothing left to compare against on that device.
2. A locally built APK is signed with your **debug keystore**, while the Play build is signed with the Play App Signing key. Upgrading across those signatures is impossible (`INSTALL_FAILED_UPDATE_INCOMPATIBLE`) → you are forced to uninstall → **the SharedPreferences data you are trying to protect is wiped before the test even starts**.

Recommended rig (do this *before* Stage 1, on the test device or, better, on a second device/emulator):
- Note the current tax % and margin values from ASETUKSET.
- Uninstall the Play build; install the **current repo's Debug Android build** from Visual Studio (debug keystore, `versionCode 1`). Set the two settings to distinctive values (e.g. `1.23` / `0.37`) so survival is unambiguous.
- From then on, every MAUI build (`ApplicationVersion = 2`) upgrades over that Debug build with the same key. The settings-preservation test is then meaningful.
- Optional snapshot before each stage:
  `adb shell run-as com.companyname.s_hk_hinta_app ls shared_prefs`
  `adb shell run-as com.companyname.s_hk_hinta_app cat shared_prefs/com.companyname.s_hk_hinta_app_preferences.xml`

Keep the Play build installed on a *second* device so you always have a reference for UI parity.

### F3 🔎 `TabbedPage` is not obsolete in MAUI — the plan's biggest unknown is settled

I read the current `Microsoft.Maui.Controls.TabbedPage` source: no `[Obsolete]`, full handler support (`ITabbedView`), `BarBackgroundColor` / `BarTextColor` / `SelectedTabColor` / `UnselectedTabColor` all present with the same bindable properties. No Shell rewrite is needed for Stage 2.

### F4 ⚠️ …but bottom tab placement has no equivalent

`android:TabbedPage.ToolbarPlacement="Bottom"` (MainPage.xaml line 5–6) is a Xamarin.Forms Android-specific attached property. There is no MAUI equivalent on `TabbedPage`: MAUI's `TabbedPage` on Android puts the tab strip at the **top**. So Stage 2 will visually regress the tab bar position unless we decide otherwise. Options (decision **D3**):

- **A — accept top bar in Stage 2** (cheapest, keeps the migration diff honest), then convert to a bottom bar as a separate Stage 5b: either Shell with a `TabBar` (bottom by default on Android) or a hand-built bottom bar inside one `ContentPage`.
- **B — convert to Shell `TabBar` during Stage 2** (one jump to the final look, but mixes a UI redesign into a migration commit).

Recommendation: **A**.

### F5 ⚠️ targetSdk 34 cannot be held by editing the manifest

In new-style .NET Android / MAUI projects the API level comes from the TFM, and the manifest's `uses-sdk` values are reconciled by the build with warnings, not honoured blindly. From the [.NET for Android error and warning reference](https://learn.microsoft.com/en-us/dotnet/android/messages/):

- **XA4211** — `@android:targetSdkVersion` in the manifest is *less than* `$(TargetFrameworkVersion)`; the build uses the TFM's API level for ACW compilation.
- **XA1006** — warning that `TargetFrameworkVersion` (API level) is higher than `targetSdkVersion`.
- **XA1036** — `minSdkVersion` in the manifest must not be set at all; set `<SupportedOSPlatformVersion>` instead.

So the plan's "keep `targetSdkVersion=34` in the manifest" is not a supported mechanism. Real options (decision **D1**):

- **A** — drop the `<uses-sdk>` element entirely, set `<SupportedOSPlatformVersion>31</SupportedOSPlatformVersion>` for minSdk, and accept the target SDK that MAUI 10's `net10.0-android` implies (API 36 → edge-to-edge and friends become your problem).
- **B** — pin the platform band in the TFM if the installed workload offers it (e.g. `net10.0-android35.0` / `...34.0`). This is the supported way to keep an older target; **availability must be confirmed at Stage 1 by the compiler (XA0001 = unsupported band)**.
- **C** — stay on an older MAUI band; conflicts with the "MAUI 10 is the only supported version" finding, so treat as last resort.

Whatever we pick, Stage 1's USER CHECK must include reading the build output for `XA1006`/`XA4211` and dumping the merged manifest (Part F) so the decision is based on the APK we shipped, not on the file we edited.

### F6 ⚠️ The culture instruction in the plan is self-contradicting, and the fix changes visible output

`MainActivity.SetLocale()` (lines 47–56) only sets the culture **of the UI thread**. Today the widget worker, the notification and the status-bar icon run on WorkManager threads, where `CurrentCulture` is not fi-FI. So:

- `PriceWidgetProvider.ApplyWidgetData` formats "Nyt {price:F2} c/kWh" → today a **dot** decimal, after the fix a **comma**.
- `NotificationHelper.CreateStatusBarIcon` draws `CurrentPrice.ToString("F2")` into the status-bar bitmap → the comma descends below the baseline, changing how that tiny icon looks.

The plan says both "keep the culture setup exactly as is" and "also set `DefaultThreadCurrentCulture/UICulture`". Decide (decision **D2**); the honest framing in the commit message is "this is a behaviour fix, not a mechanical port". Placement matters more than the plan suggests: set it in `Platforms/Android/MainApplication.cs` → `OnCreate` (earliest code in *every* process start, including widget-only and boot starts), not only in `MainActivity`.

### F7 🔎 `Color.R/G/B/A` are 0–1 doubles in Xamarin.Forms, and 0–1 floats in MAUI

MainPage.xaml.cs lines 469 and 485 use `new Color(barColor.R, barColor.G, barColor.B, 0.28 / 0.85)`. I checked the Xamarin.Forms source: `R/G/B/A` return 0–1 (not bytes), and the double constructor expects 0–1. MAUI's `Microsoft.Maui.Graphics.Color` is the same convention (floats 0–1). So those two lines port unchanged — no byte/float trap. Two real caveats: MAUI's `Color` is a **class**, not a struct (so `Color.Default` is gone, and a `Color` field can be `null`), and `Color.FromHex(...)` (lines 432–435, 636–639) may be spelled differently in MAUI — try `Color.FromArgb("#34D399")` first; if the compiler objects, use whatever hex parser MAUI 10 exposes. This is a five-site, compile-driven fix; note it in the Stage 2 commit message.

### F8 🔎 The two settings readers disagree on defaults, and one branch is dead

- MainPage lines 38–46: `if (Preferences.ContainsKey(...)) taxPercentage = Preferences.Get("TaxPercentage", 1.10);` — the `1.10` default is unreachable, because the read only happens when the key exists. `else → 1.0`.
- Widget line 301: `Preferences.Get("TaxPercentage", 1.0)`.

Keep both numbers verbatim during the migration (put the default at the *call site*, not in `SettingsStore`), otherwise the UI and the widget silently disagree for a user who has never opened ASETUKSET. Fix the redundancy later, as its own commit.

### F9 🔎 Dead code and never-compiled resources: do not migrate them

| Item | Evidence |
|---|---|
| `Resources/layout/simple_widget_layout.xml` | tracked, but **not** in the old csproj's `AndroidResource` list and referenced nowhere → it has never been compiled. MAUI auto-includes everything under `Platforms/Android/Resources`, so moving it would *newly* compile it. Leave it. |
| `Assets/*.ttf` (BebasNeue, VELLINE, Joynoted, IndieFlower) | listed as `EmbeddedResource` in the Android csproj; none of them is one of the six font aliases. Unused. |
| `Price.cs` (`Price`, `RootObject`) | unused; `Services.PriceDataService`+`Services.Price` replaced it. |
| `DateExtension.ToFormat24h` | unused; the comment says so. |
| `WidgetUpdateScheduler.CancelWidgetUpdates`, `NotificationHelper.CancelPriceNotification` | never called. |
| `Resources/Resource.designer.cs`, `Properties/AssemblyInfo.cs` (Android) | legacy-generated / legacy-attribute based; MAUI generates the first and does not use the second. |

Recommendation (decision **D5**): do not carry dead code across; note the exclusions in the Stage 2 / Stage 3 commit messages so the diff is explainable. If you prefer a pure "move everything" migration for reviewability, say so and I migrate `Price.cs` and `DateExtension.cs` too — they compile either way.

### F10 🔎 `Xamarin.AndroidX` pins must not be carried into MAUI

The old Android csproj pins `Xamarin.AndroidX.Core 1.12.0.3`, `…Lifecycle.* 2.6.2.3` and `…Work.Runtime 2.9.0`. MAUI 10 pulls much newer transitive AndroidX versions; keeping those pins produces **NU1605 package-downgrade errors**. In the MAUI csproj reference only `Xamarin.AndroidX.Work.Runtime`, at whatever version resolves cleanly against MAUI 10 (2.10.x line).

### F11 🔎 `Microsoft.CSharp` is a netstandard2.0-only dependency

Both old csprojs reference it because `netstandard2.0` needs it for `dynamic` (heavily used in `MainPage` and `PriceDataService`). On `net10.0-android` it is built in → **drop the package reference**. Do not "port" it.

### F12 🔎 Three csproj properties disappear, and one legacy permission is dropped

- `AndroidHttpClientHandlerType=Xamarin.Android.Net.AndroidClientHandler` is not a .NET-for-Android property; the default handler (`AndroidMessageHandler`) is native. Drop it and rewrite the explanatory comment in `PriceDataService.cs` lines 34–39, which currently justifies the *absence* of a custom handler by pointing at that property.
- Legacy `[assembly: UsesPermission(...)]` in Android `Properties/AssemblyInfo.cs` contributes to the merged manifest, so the installed APK likely also carries `WRITE_EXTERNAL_STORAGE`. MAUI declares permissions only in the manifest, so after the migration the permission set shrinks to the four in `AndroidManifest.xml`. Harmless, but it means the merged manifests will not be identical — don't chase that difference.
- `android:package`, `android:versionCode`, `android:versionName` and the whole `<uses-sdk>` element move out of the manifest into MSBuild properties (`ApplicationId`, `ApplicationVersion`, `ApplicationDisplayVersion`, `SupportedOSPlatformVersion`).

### F13 ✅ ~~`@style/MainTheme` inherits from a Xamarin.Forms resource~~ — **corrected during Stage 1: MAUI ships the compatibility aliases**

The original finding was wrong. Verified inside `Microsoft.Maui.aar` → `res/values/styles.xml` (from the MAUI 9.0.111 package on this machine, extracted to `C:\Users\ronie\AppData\Local\Temp\opencode\mauicore\x\`):

```xml
<!-- Themes for Xamarin.Forms backwards compatibility -->
<style name="MainTheme" parent="Maui.MainTheme" />
<style name="MainTheme.Base" parent="Maui.MainTheme" />
<style name="MainTheme.NoActionBar" parent="Maui.MainTheme.NoActionBar" />
<style name="AppTheme" parent="Maui.MainTheme" />
<style name="AppTheme.NoActionBar" parent="Maui.MainTheme.NoActionBar" />
```

So the legacy file (`Sähköhinta App.Android/Resources/values/styles.xml`, `<style name="MainTheme" parent="MainTheme.Base">`) **does** resolve under MAUI: `MainTheme.Base` exists and chains to `Maui.MainTheme` → `Maui.MainTheme.Base` (`Theme.MaterialComponents.DayNight`, plus the `values-v35` edge-to-edge opt-out). Stage 3 therefore copies the legacy `styles.xml` and `colors.xml` into `SahkoSpot/Platforms/Android/Resources/values/` as-is — the five `<item>`s (`colorPrimary`, `colorPrimaryDark`, `colorAccent`, `android:navigationBarColor`, `android:windowBackground`) override MAUI's theme without re-parenting anything. Two consequences:

- MAUI's own `Maui.MainTheme.Base` also *reads* `@color/colorPrimary|colorPrimaryDark|colorAccent`, which is why the VS template generates `Platforms/Android/Resources/values/colors.xml` with exactly those three names. The Stage 1 scaffold already has that template file (MAUI purple); Stage 3 replaces its **values** with the legacy Aurora ones, keeping the same three names.
- ⚠️ But **`MainTheme`/`MainTheme.Base` chain to `Maui.MainTheme`, which has an action bar.** MAUI's template runs the activity on `Maui.SplashTheme` → `Maui.MainTheme.NoActionBar`, and MAUI's own `TabbedPage`/page handlers draw their own app bar — so an activity theme that keeps an ActionBar gives you **two top bars**. See D8 for what Stage 3 does about this.

### F14 🔎 `dynamic` + Release trimming is the one Release-only hazard

`MainPage` and `PriceDataService` use `dynamic` over `JToken`s, and Newtonsoft reflects. MAUI's default Release settings (framework-only trimming, no AOT) should be fine — but if Release misbehaves where Debug works, the first thing to suspect is `dynamic`, and the fix is to type the tokens as `JToken`/`JArray` instead. Keep this in the Stage 6 notes; do not pre-emptively rewrite.

### F15 🔎 Housekeeping the plan asks for is already done — and one target does not exist

There is no `UpgradeLog*.htm`, and no stale `obj/Debug/net10.0-android` (the Android project's `obj/Debug` holds only `130`, `lp`, `stamp`, `TempPE` and v13.0 caches). There is **no `CLAUDE.md` in the repository at all**, so Stage 7's "update CLAUDE.md (Technology Stack, Build, Common Commands)" has nothing to update — decision **D4** (recommend: write a short one in Stage 7).

### F16 🔎 `Widget…Prefs` and the tercile palette

- The widget's own cache lives in a **named** container, `SahkoHintaWidgetPrefs` (`PriceWidgetProvider.cs` lines 24, 99, 115), accessed through raw `context.GetSharedPreferences` — completely untouched by the Essentials→MAUI Preferences swap. Good news: the widget's cached prices survive the migration too.
- The mint/amber/rose palette and `GetTercileBounds`/`GetPriceColor` exist **twice** (`MainPage.xaml.cs` 622–640, `PriceWidgetProvider.cs` ~530–556) and can drift. Optional Stage 5b: one shared helper used by both. Not during the migration.

---

## Part B — Decisions I need before Stage 0

| # | Question | My recommendation |
|---|---|---|
| **D1** | targetSdk: accept MAUI 10's API level, or pin a platform band in the TFM? | Try band-pinning at Stage 1; if the workload rejects it, accept the MAUI 10 level and schedule edge-to-edge as its own change. |
| **D2** | Culture: thread-local (today's behaviour) or process-wide? | Process-wide via `MainApplication.OnCreate`, and expect the widget's decimal comma + a different status-bar icon; verify both on device. |
| **D3** | Bottom tab bar: keep `TabbedPage` (top bar) or convert to Shell `TabBar` now? | Keep `TabbedPage` in Stage 2; bottom bar as Stage 5b. |
| **D4** | `CLAUDE.md` doesn't exist — create it in Stage 7? | Yes, ~30 lines, MAUI-accurate. |
| **D5** | Migrate dead code (`Price.cs`, `DateExtension.cs`, `simple_widget_layout.xml`, old `Assets/*.ttf`)? | No; list the exclusions in commit messages. |
| **D6** | `RootNamespace` for the new project | `Sahkonhinta_App`. The project/folder is ASCII (`SahkoSpot`) as the plan requires, but keeping the namespace means 6 namespaces, 4 `x:Class` values and the `Sahkonhinta_App.Services` import don't move, and the `Resource` alias becomes `global::Sahkonhinta_App.Resource`. A full namespace rename to `SahkoSpot.*` is a separate mechanical pass. |
| **D7** | MAUI template's `Resources/AppIcon`, `Resources/Splash`, `Resources/Raw` | Remove those items; launcher identity comes from the migrated `mipmap-*` resources and `[Activity(Icon = "@mipmap/icon")]`. |

---

## Part C — Target layout

```
SahkoSpot/
  SahkoSpot.csproj
  MauiProgram.cs
  App.xaml / App.xaml.cs
  MainPage.xaml / MainPage.xaml.cs
  SettingsStore.cs                     (new)
  Services/PriceDataService.cs
  Resources/Fonts/*.ttf                (6 files, from the shared project)
  Platforms/Android/
    AndroidManifest.xml
    MainApplication.cs                 (template + culture init)
    MainActivity.cs                    (from the old project, re-based on MauiAppCompatActivity)
    MainApplication? no: NotificationHelper.cs
    PriceWidgetProvider.cs
    WidgetUpdateService.cs             (worker + scheduler + BootReceiver)
    Resources/
      layout/widget_layout.xml
      drawable/*.xml                   (5 files)
      xml/widget_info.xml
      values/styles.xml, colors.xml, strings.xml
      mipmap-anydpi-v26/*.xml, mipmap-*/icon.png + launcher_foreground.png
```

Everything from the old `Resources/` tree moves under `Platforms/Android/Resources/` (MAUI auto-includes it; there is no `AndroidResource` item list any more — that is exactly why `simple_widget_layout.xml` must not move, F9).

---

## Part D — Stages, file by file

Rules that apply to every stage: **I never build**; one commit per stage; stop at each USER CHECK; `git mv` for moves; the old projects stay untouched and buildable until Stage 7.

### Stage 0 — Branch and baseline (no file changes)

```powershell
git checkout -b maui-migration
git add IMPLEMENTATION.md hey-as-you-might-purrfect-nebula.md
git commit -m "docs: add MAUI migration plan and implementation notes"
```

Before leaving Stage 0, set up the F2 rig (debug-keystore install of the current build + recorded settings). Also confirm `git status` stays clean after a VS build, i.e. the existing `.gitignore` already covers `bin/`, `obj/` for the new folder.

**USER CHECK:** branch exists, current build still runs, tax/margin values recorded.

### Stage 1 — Scaffold the new project (template only, still nothing of yours inside)

You do the template in Visual Studio (it needs the workload), then I edit it. Files VS creates, I then change:

| File | Change |
|---|---|
| ➕ `SahkoSpot/SahkoSpot.csproj` | `<TargetFramework>net10.0-android</TargetFramework>` (drop the iOS/macCatalyst/Windows TFMs the template adds), `<RootNamespace>Sahkonhinta_App</RootNamespace>` (D6), `<OutputType>Exe`, `<UseMaui>true`, `<SingleProject>true`, `<SupportedOSPlatformVersion>31</SupportedOSPlatformVersion>`, `<Nullable>disable</Nullable>`, `<ApplicationId>com.companyname.s_hk_hinta_app</ApplicationId>`, `<ApplicationDisplayVersion>1.1</ApplicationDisplayVersion>`, `<ApplicationVersion>2</ApplicationVersion>`, `<ImplicitUsings>enable</ImplicitUsings>`. Remove `Resources/AppIcon`, `Resources/Splash`, `Resources/Raw` items (D7). Add `Newtonsoft.Json 13.0.1` and `Xamarin.AndroidX.Work.Runtime` at a MAUI-10-compatible version (F10). No `Microsoft.CSharp` (F11). |
| ➕ `MauiProgram.cs` | `MauiApp.CreateBuilder()` + `UseMauiApp<App>()`; `ConfigureFonts` with the six aliases (Stage 2 fills it in); optionally the culture lines from D2. |
| ➕ `Platforms/Android/MainApplication.cs` | template version; culture init lands in Stage 4. |
| ➕ `Platforms/Android/MainActivity.cs` | template version; **deleted again in Stage 3** when the real one moves in (so `git mv` pairs cleanly). |
| ➕ `Platforms/Android/AndroidManifest.xml` | template version; Stage 3 reconciles it with the old one. |
| ➕ `App.xaml`, `App.xaml.cs`, `MainPage.xaml`, `MainPage.xaml.cs` (template) | placeholders — **deleted in Stage 2** right before the real files are moved in. |
| ✏️ `Sähköhinta App.sln` | add `SahkoSpot` by hand-editing the text (a `Project(...)` entry for the MAUI project type GUID `FAE04EC0-…` + `ProjectConfiguration`/`NestedProjects` entries). Avoid `dotnet sln add`, which rewrites the legacy solution format and produces a noisy diff. |

**USER CHECK:** build + deploy `SahkoSpot` (empty template app). Then: package id is unchanged, `versionCode` is 2, and — critically — read the build output for **XA1006 / XA4211 / XA0001** and dump the merged manifest (Part F) → this is the evidence that settles **D1** and **F5**. If band-pinning is impossible, we decide the target SDK here and not later.

### Stage 2 — Move the shared project into MAUI

First delete the template's `App.xaml*` and `MainPage.xaml*`, then:

| Action | From → To |
|---|---|
| 🔀 | `Sähköhinta App/Sähköhinta App/App.xaml` + `.xaml.cs` → `SahkoSpot/` |
| 🔀 | `…/MainPage.xaml` + `.xaml.cs` → `SahkoSpot/` |
| 🔀 | `…/Services/PriceDataService.cs` → `SahkoSpot/Services/` |
| 🔀 | `…/Fonts/*.ttf` (6) → `SahkoSpot/Resources/Fonts/` |
| ➖ | `…/AssemblyInfo.cs` (six `ExportFont` attributes + `XamlCompilation`) → replaced by `ConfigureFonts` + MAUI's compiled XAML, which is on by default |
| ➖ | `…/Price.cs`, `…/DateExtension.cs` (F9 / D5) |
| ➕ | `SahkoSpot/SettingsStore.cs` |
| ✏️ | `SahkoSpot.csproj`: add `<MauiFont Include="Resources\Fonts\*" />` |

Per-file edits:

- **App.xaml**: root element unchanged, xmlns → `http://schemas.microsoft.com/dotnet/2021/maui` (+ `http://schemas.microsoft.com/winfx/2009/xaml` for `x:`). `x:Class="Sahkonhinta_App.MainPage"`/`App` stay as they are (D6).
- **App.xaml.cs**: `using Xamarin.Forms;` → `using Microsoft.Maui.Controls;` (+ `Microsoft.Maui.Controls.Xaml` for the `XamlCompilation`-style attributes if any remain). `MainPage = new MainPage();` still works in MAUI 10; the newer `Window`-based wiring is optional and not needed.
- **MainPage.xaml**: xmlns swap; **remove lines 5–6** (`xmlns:android` + `android:TabbedPage.ToolbarPlacement`, F4/D3). Everything else — `Frame` (~10 uses), `ListView` (2), `ResourceDictionary`, `LinearGradientBrush` in styles and `Setter.Value`, `Span`, `CharacterSpacing`, `StringFormat`, `StaticResource` — exists in MAUI XAML. `Frame` and `ListView` are obsolete **with warnings only**; keep them, migrate to `Border`/`CollectionView` later.
- **MainPage.xaml.cs**: `using Xamarin.Forms;` → `using Microsoft.Maui.Controls;`; add `using Microsoft.Maui.Graphics;` (for `Color`). Line 66 `Device.BeginInvokeOnMainThread(...)` → `Dispatcher.Dispatch(async () => …)` (guaranteed on `Page`; `MainThread.BeginInvokeOnMainThread` also exists in MAUI but in a different namespace — prefer the dispatcher). `DisplayAlert` at lines 85, 90, 341, 348 and `IsVisible`, `ItemsSource`, `Placeholder`, `Width` (line 402: `Application.Current.MainPage?.Width`) all carry over. `Color.FromHex` at 432–435, 636–639 → see F7. Lines 469/485 need no change (F7). Lines 38–51 and 325/355 → `SettingsStore`.
- **Services/PriceDataService.cs**: **no functional change.** Keep the static `HttpClient`, the 5-minute cache, `DateParseHandling.None`, the `"yyyy-MM-dd"` prefix filter, the internal ×10 unit convention, the `>4 hours` tomorrow gate, and `GetRawPriceDataAsync`'s JArray contract (lines ~302–314) — the widget depends on that shape. Only edit the comment block at lines 34–39 (F12).
- **➕ SettingsStore.cs** (the F1 safety net; defaults stay at the call sites, F8):

```csharp
using Microsoft.Maui.Storage;

namespace Sahkonhinta_App.Services
{
    /// Single reader/writer for the two user settings (TaxPercentage, SpotProvision).
    /// MAUI's default Preferences container is the same SharedPreferences file
    /// Xamarin.Essentials used (both call GetDefaultSharedPreferences), so the
    /// legacy lookup below is normally a no-op; it exists so a build that used a
    /// named Essentials container can never lose the values.
    public static class SettingsStore
    {
        public const string TaxKey = "TaxPercentage";
        public const string ProvisionKey = "SpotProvision";

        static string LegacyContainer => $"{AppInfo.Current.PackageName}.xamarinessentials";

        public static double Get(string key, double defaultValue)
        {
            if (Preferences.ContainsKey(key))
                return Preferences.Get(key, defaultValue);

            if (Preferences.ContainsKey(key, LegacyContainer))
            {
                var migrated = Preferences.Get(key, defaultValue, LegacyContainer);
                Preferences.Set(key, migrated);   // copy forward once
                return migrated;
            }
            return defaultValue;
        }

        public static void Set(string key, double value) => Preferences.Set(key, value);
    }
}
```

- **➕ MauiProgram.cs `ConfigureFonts`** — the alias mapping the plan lists, made concrete (note the *Medium* weight is aliased to plain `SpaceGrotesk`, exactly as `ExportFont` did):

```csharp
builder.ConfigureFonts(fonts =>
{
    fonts.AddFont("SpaceGrotesk-Medium.ttf", "SpaceGrotesk");
    fonts.AddFont("SpaceGrotesk-SemiBold.ttf", "SpaceGroteskSemiBold");
    fonts.AddFont("SpaceGrotesk-Bold.ttf", "SpaceGroteskBold");
    fonts.AddFont("Inter-Regular.ttf", "Inter");
    fonts.AddFont("Inter-SemiBold.ttf", "InterSemiBold");
    fonts.AddFont("Inter-Bold.ttf", "InterBold");
});
```

Commit: `feat(maui): port shared UI and price service to .NET MAUI 10` — body must mention: six fonts now via `ConfigureFonts`, `ExportFont` file removed, `Device.BeginInvokeOnMainThread` → dispatcher, `FromHex` spelling adjusted (F7), dead `Price.cs`/`DateExtension.cs` not carried (F9), `Microsoft.CSharp` dropped (F11), and that the bottom tab bar is temporarily at the top (F4).

**USER CHECK:** app runs; HINNAT/ASETUKSET tabs present (bar may be at the top); fonts render in Space Grotesk / Inter; prices with comma decimals; hourly and 15-min lists; chart draws with mint/amber/rose; VAT + margin recalculate and survive a restart (this is the first settings check — take the `run-as` snapshot from F2 before *and* after); no `Invalid CSS property`/XAML parse exceptions in the output window.

### Stage 3 — Move the native Android layer

Delete the template's `Platforms/Android/MainActivity.cs` and `AndroidManifest.xml` first so the moves pair as renames.

| Action | From → To |
|---|---|
| 🔀 | `…App.Android/MainActivity.cs` → `SahkoSpot/Platforms/Android/MainActivity.cs` |
| 🔀 | `…App.Android/PriceWidgetProvider.cs` → `SahkoSpot/Platforms/Android/` |
| 🔀 | `…App.Android/WidgetUpdateService.cs` → `SahkoSpot/Platforms/Android/` |
| 🔀 | `…App.Android/NotificationHelper.cs` → `SahkoSpot/Platforms/Android/` |
| 🔀 | `…App.Android/Resources/layout/widget_layout.xml` → `…/Platforms/Android/Resources/layout/` |
| 🔀 | `…/Resources/drawable/*.xml` (5) → `…/Resources/drawable/` |
| 🔀 | `…/Resources/xml/widget_info.xml` → `…/Resources/xml/` |
| 🔀 | `…/Resources/values/{styles,colors,strings}.xml` → `SahkoSpot/Platforms/Android/Resources/values/` (`styles.xml` + `strings.xml` verbatim, `colors.xml` merges with the template's, F13) |
| 🔀 | `…/Resources/mipmap-anydpi-v26/*.xml`, `mipmap-*/icon.png`, `mipmap-*/launcher_foreground.png` → `…/Resources/…` |
| 🔀 | `…App.Android/Properties/AndroidManifest.xml` → `SahkoSpot/Platforms/Android/AndroidManifest.xml` |
| ➖ | `Resources/Resource.designer.cs` (generated by the build in MAUI) |
| ➖ | `Properties/AssemblyInfo.cs` (legacy attributes; permissions move to the manifest, F12) |
| ➖ | `Resources/layout/simple_widget_layout.xml`, `Assets/*.ttf` (F9) |
| ➖ | old `MainActivity`'s `Xamarin.Forms.Forms.Init` + `Xamarin.Essentials.Platform.Init/OnRequestPermissionsResult` lines |

Edits after the move:

- **`Resource` alias** (3 files: `PriceWidgetProvider.cs` line 14, `NotificationHelper.cs` line 9, and anywhere else the alias appears) → `using Resource = global::Sahkonhinta_App.Resource;` per D6.
- **`MainActivity`**: base class `Xamarin.Forms.Platform.Android.FormsAppCompatActivity` → `MauiAppCompatActivity`; delete `Forms.Init` and both `Xamarin.Essentials.Platform` calls; keep `[Activity(...)]` attributes verbatim (`Label = "SähköSpot"`, `Icon = "@mipmap/icon"`, `MainLauncher = true`, the five `ConfigurationChanges`) **except** `Theme`, which becomes `"@style/MainTheme.NoActionBar"` per D8; keep the notification-permission request (code 1001) and the two `WidgetUpdateScheduler` calls exactly where they are (after `LoadApplication` equivalent, i.e. `base.OnCreate`).
- **`PriceWidgetProvider`**: keep `[BroadcastReceiver(Label = "SähköSpot", Exported = true, Name = "com.sahkonhinta.widget.PriceWidgetProvider")]`, the `APPWIDGET_UPDATE` filter and `[MetaData("android.appwidget.provider", Resource = "@xml/widget_info")]` **character-for-character** — the installed widget instance is bound to that Java class name. Replace lines 301–302 with `SettingsStore.Get(SettingsStore.TaxKey, 1.0)` / `SettingsStore.Get(SettingsStore.ProvisionKey, 0.0)`. Everything else (RemoteViews, bitmap chart, `SahkoHintaWidgetPrefs` cache, `MaxCacheAge`, partial-update hint, refresh PendingIntent with `Immutable`) stays.
- **`WidgetUpdateService`**: `AndroidX.Work` `Worker`/`PeriodicWorkRequest`/`Data` unchanged; the `(OneTimeWorkRequest)builder.Build()` cast and `SetExpedited(OutOfQuotaPolicy.RunAsNonExpeditedWorkRequest)` stay; `BootReceiver`'s `[BroadcastReceiver(Enabled = true, Exported = true)]` + `ACTION_BOOT_COMPLETED`/`ACTION_MY_PACKAGE_REPLACED` filter stay (note: with `targetSdk` raised, `RECEIVE_BOOT_COMPLETED` on Android 15+ still works for this kind of receiver, but confirm the boot path on device, Stage 4).
- **`NotificationHelper`**: unchanged.
- **Manifest**: delete `package`, `android:versionCode`, `android:versionName`, `<uses-sdk>` (they became MSBuild properties, F12); keep the four `uses-permission` lines and `installLocation`; keep `<application android:label="SähköSpot.Android" …>` but change its `android:theme="@style/MainTheme"` (the legacy manifest really does have one) to `@style/MainTheme.NoActionBar`, and give `MainActivity` the same theme per D8 — under MAUI the action-bar-keeping parent would produce a second top bar.
- **`styles.xml` / `colors.xml`**: copy both legacy files to `SahkoSpot/Platforms/Android/Resources/values/` unchanged — MAUI 9 provides the `MainTheme`/`MainTheme.Base` compatibility aliases (F13, verified). Overwrite the template's `colors.xml` values with the Aurora ones, keeping the three names MAUI itself reads.
- **Theme & splash (D7/D8)**: no splash image exists in the legacy app and none is added — the template's `Resources/Splash` + `MauiSplashScreen` are deleted at Stage 3, and the launch screen stays what it is today: `MainTheme`'s `android:windowBackground` = `@color/colorPrimaryDark`. `MainActivity` uses `@style/MainTheme.NoActionBar` (D8), not `Maui.SplashTheme` and not plain `MainTheme`.

Commit: `feat(maui): move widget, notification and WorkManager layer to MAUI platform project`.

**USER CHECK:** the widget you already placed on the home screen **survives the install** (same receiver name); it shows the cached price immediately, then refreshes; the refresh button works; the chart bitmap re-renders when you resize the widget; after a device reboot the widget updates within ~15 min; the ongoing notification is present with the price in the status bar; logcat filtered on `SahkoWidget` shows no `ResourceNotFoundException` / `SecurityException` / `ClassNotFoundException: com.sahkonhinta.widget.PriceWidgetProvider`.

### Stage 4 — MainActivity extras (culture, permissions, receiver identity)

- ✏️ `Platforms/Android/MainApplication.cs`: set `CultureInfo.DefaultThreadCurrentCulture`/`CurrentUICulture` to `fi-FI` **before** `base.OnCreate` (earliest hook in every process, F6) — pending **D2**.
- ✏️ `MainActivity.cs`: keep `SetLocale()` for the UI thread; keep the POST_NOTIFICATIONS request; add a comment about why we don't use MAUI's `Permissions` API (behaviour parity).
- ➖ Nothing else. **Only if** the widget vanished after an upgrade install (i.e. the ACW name changed and the manifest now carries a `crc64…` class), pin it: add `[Register("com.sahkonhinta.widget.PriceWidgetProvider", DoNotGenerateAcw = true)]` on `PriceWidgetProvider`. The old manifest comment says the receiver was already moved off a generated name, so this should be unnecessary — that is the whole point of checking the merged manifest (Part F) before reaching for it.
- ⚠️ If **D1 = A** (raised target SDK), also handle edge-to-edge here or explicitly defer it to Stage 5b, and say which in the commit message.

Commit: `fix(maui): initialise fi-FI culture process-wide and preserve notification permission flow`.

**USER CHECK:** kill the app and reboot the phone; at the next hour boundary the widget, notification and status-bar number update without opening the app; **check the widget's decimal separator and the status-bar icon glyph** (the F6 change is visible here); if D2 was declined, confirm they stayed as they are today.

### Stage 5 — UI parity pass (deferred items land here)

Concrete edits, in this order:

1. **Bottom tab bar (D3 / F4)** — pick one: accept the top bar, or convert `MainPage` to Shell `TabBar`/a custom bottom bar. If converted, `App.xaml.cs` wiring (`MainPage = new MainPage()`) becomes the Shell, and `TabbedPage`-only properties (`BarBackgroundColor`, `SelectedTabColor`, `UnselectedTabColor`) move to Shell's tab theming — the closest MAUI equivalent, but not a like-for-like mapping: verify the tab strip colours.
2. **Font/spacing spot-check**: `CharacterSpacing="2.6"` (line 46) and `CharacterSpacing="-1"` (lines 138, 163, 338) — MAUI interprets the value in em; the header "SähköSpot" may sit differently. Compare side by side (F2 second device).
3. **`Frame` → `Border`** and **`ListView` → `CollectionView`** (10 and 2 uses) — optional, only once the migration itself is accepted. Both are warning-only.
4. Optional: share the tercile palette between UI and widget (F16), and drop the redundant `ContainsKey` guards (F8).

Commit(s): `fix(maui): restore bottom tab bar` / `refactor(maui): replace obsolete Frame and ListView` etc.

**USER CHECK:** side-by-side against the still-installed Play build: header spacing, card corners/borders, list row heights, chart bar width/spacing, tab bar position and colours, entry field look.

### Stage 6 — Release build

- ⚠️ Leave Release settings at the MAUI defaults: framework-only trimming, **no** full trimming, **no** AOT (Newtonsoft + `dynamic`, F14).
- Test an upgrade install (not a clean install) of the **Release** build over the Debug build you have been using, so `versionCode 2` and the signing key line up.
- Re-run the Stage 3 + Stage 4 device checks: fetch, JSON parse, `dynamic` paths, 15-min toggle, chart, widget, notification, status-bar icon, settings after restart.
- If Release fails where Debug works: suspect `dynamic`/trimming first; fix by typing the tokens as `JToken`/`JArray`, or add a trimming root — decide then, don't pre-empt.

Commit: `chore(maui): verify release build behaviour parity` (or a fix commit if something changed).

**USER CHECK:** Release behaves identically to Debug on the SM-A576B.

### Stage 7 — Cleanup, only after you confirm parity

- ➖ `git rm -r "Sähköhinta App/Sähköhinta App" "Sähköhinta App/Sähköhinta App.Android"` and remove both `Project(...)` entries + configuration lines from the `.sln`.
- Keep the **iOS** project folder in the repo but out of the solution, per the plan (so it can be revived), and say so in the commit message.
- ✏️ `README.md`: the "Planned features" list is stale (widget, notification and chart all shipped in 2023–2025). Worth updating in the same pass.
- ➕ `CLAUDE.md` if **D4 = yes**, with MAUI-accurate stack/build/commands sections (F15).
- ➕ Update this file's checkboxes with the actual outcome of each USER CHECK, so the doc stays useful for the next yearly MAUI bump.

Commit: `chore: remove Xamarin.Forms projects after MAUI parity confirmed`.

---

## Part E — File inventory (every tracked file under `Sähköhinta App/`)

| Current path | Decision |
|---|---|
| `Sähköhinta App/App.xaml(.cs)` | 🔀 → `SahkoSpot/`, xmlns + usings swapped |
| `Sähköhinta App/MainPage.xaml(.cs)` | 🔀 → `SahkoSpot/`, largest edit surface |
| `Sähköhinta App/Price.cs` | ➖ dead (F9) |
| `Sähköhinta App/DateExtension.cs` | ➖ dead (F9) |
| `Sähköhinta App/AssemblyInfo.cs` | ➖ replaced by `ConfigureFonts` + MAUI compiled XAML |
| `Sähköhinta App/Services/PriceDataService.cs` | 🔀 → `SahkoSpot/Services/`, comment-only edit |
| `Sähköhinta App/Fonts/Inter-*.ttf`, `SpaceGrotesk-*.ttf` (6) | 🔀 → `SahkoSpot/Resources/Fonts/` |
| `Sähköhinta App/Sahkonhinta App.csproj` | ➖ (project leaves the solution at Stage 7) |
| `…App.Android/MainActivity.cs` | 🔀 → `Platforms/Android/`, base class + init calls change |
| `…App.Android/PriceWidgetProvider.cs` | 🔀 → `Platforms/Android/`, alias + SettingsStore |
| `…App.Android/WidgetUpdateService.cs` | 🔀 → `Platforms/Android/`, namespace only |
| `…App.Android/NotificationHelper.cs` | 🔀 → `Platforms/Android/`, alias only |
| `…App.Android/Properties/AndroidManifest.xml` | 🔀 → `Platforms/Android/AndroidManifest.xml`, restructured (F12) |
| `…App.Android/Properties/AssemblyInfo.cs` | ➖ (F12) |
| `…App.Android/Resources/Resource.designer.cs` | ➖ generated |
| `…App.Android/Resources/layout/widget_layout.xml` | 🔀 |
| `…App.Android/Resources/layout/simple_widget_layout.xml` | ➖ never compiled, unreferenced (F9) |
| `…App.Android/Resources/xml/widget_info.xml` | 🔀 |
| `…App.Android/Resources/drawable/{chart_background,price_card_background,widget_background,ic_stat_electric,ic_widget_refresh}.xml` | 🔀 |
| `…App.Android/Resources/values/{styles,colors,strings}.xml` | 🔀 (styles: merge, F13) |
| `…App.Android/Resources/mipmap-*` (12 png + 2 xml) | 🔀 |
| `…App.Android/Assets/*.ttf` (4), `Assets/AboutAssets.txt` | ➖ unused (F9) |
| `…App.Android/Resources/AboutResources.txt` | ➖ |
| `…App.Android/Sahkonhinta App.Android.csproj` | ➖ |
| `…App.iOS/**` | untouched, leaves the solution |

---

## Part F — Device commands for the verification steps

```powershell
# settings container: name + content (F1, F2)
adb shell run-as com.companyname.s_hk_hinta_app ls shared_prefs
adb shell run-as com.companyname.s_hk_hinta_app cat shared_prefs/com.companyname.s_hk_hinta_app_preferences.xml

# merged manifest of the APK you actually shipped: receiver class, package, versionCode, SDK levels
# (path to aapt from the installed Android SDK build-tools)
aapt dump xmltree SahkoSpot\bin\Debug\net10.0-android\...-signed.apk AndroidManifest.xml

# upgrade install: verify package, versionCode and signing identity before installing
adb shell dumpsys package com.companyname.s_hk_hinta_app | Select-String versionCode,versionName,signature

# widget / worker / notification logs
adb logcat -s SahkoWidget WorkManager MonoRuntime AndroidRuntime
```

The plan's device checklist stays valid; add these four: merged manifest shows the **unchanged** receiver name `com.sahkonhinta.widget.PriceWidgetProvider`; `shared_prefs` filename unchanged before/after Stage 2; no new `SecurityException` from the raised `targetSdk`; the settings snapshot equals the recorded values after every stage.

---

## Part G — What I need to start

Answers to **D1–D7** (Part B), and confirmation of the F2 test rig (which device gets the Play build, which gets the Debug build). Everything else is ready: Stage 0 is two commands and Stage 1 needs you to run the VS template, after which I take over the csproj, `MauiProgram.cs` and the solution edit.

---

## Part H — Stage 1 execution record (2026-12-04): what actually got built, and two facts that change D1

Written after Stage 1 was committed. It supersedes parts of Part A/B/C where they conflict, and says so explicitly.

### H1 Toolchain that is actually installed now

| | was assumed | is actually installed |
|---|---|---|
| Visual Studio | 17.10+ for MAUI 10 | **17.14.37906.3** (updated 2026-12-04) |
| .NET SDK | 8.0.204 → 10.x | **9.0.321** (8.0.204 was removed by the update) |
| MAUI workload | `maui-windows` for MAUI 10 | **`maui-windows 9.0.111`**, i.e. **.NET MAUI 9**, not 10 |
| Android workload | 10-band | **`android 35.0.78`**, `Microsoft.Android.Ref.35` |
| Android SDK | platforms + build-tools for API 36 | platforms **android-31…35**, build-tools **32.0.0, 35.0.0** — no 36 |
| JDK | 17 | **17.0.14** at `C:\Program Files (x86)\Android\openjdk\jdk-17.0.14` |

### H2 ⚠️ Deviation from the plan: MAUI **9** now, MAUI 10 as a separate one-line bump

The VS update installed the .NET 9 band, and MAUI 10 cannot be installed on this machine as it stands:

- `dotnet workload install maui` fails offline (`NETDL001` 403 Forbidden on the offline-feed probe, `NU1303`), and the local sdk-manifest bands only cover `8.0.100` and `9.0.100`.
- `dotnet new maui --framework net10.0` errors with `NU1103` (no MAUI 10 packages available from the configured feeds).
- `net10.0-android` compiles against API 36 by default, and `platforms;android-36` + `build-tools;36.x` are not installed — that would be `XA5207` before a single C# line was compiled. `sdkmanager` *does* list `platforms;android-36` and `build-tools;36.0.0`, so it is installable, but it is your UAC/GUI step.

**Consequence:** Stage 1 scaffold targets **`net9.0-android35.0`** with `SupportedOSPlatformVersion 31.0` and implicit `TargetPlatformVersion 35.0`. Everything else in the plan is unchanged. The upgrade to MAUI 10 is now a **single line** in `SahkoSpot/SahkoSpot.csproj`:

```xml
<TargetFramework>net10.0-android36.0</TargetFramework>
```

…plus the installs (.NET 10 SDK + `Microsoft.VisualStudio.Workload.NetCrossPlat;includeRecommended` from the VS Installer, or `dotnet workload install android maui` from an elevated/online prompt; then `sdkmanager "platforms;android-36" "build-tools;36.0.0"`). VS 2022 17.12+ can technically build `net10.0-android` (it emits a non-fatal `Net10NotCompatibleWithVS17` warning), but VS 2026 is the supported IDE for MAUI 10.

**Stage order therefore becomes: 1→4 on MAUI 9 (all device-verifiable now), then the MAUI 10 / API 36 bump before Stage 6 (Release + Play).**

### H3 🔴 Two facts that change the premise of D1 (target SDK)

- **Google Play has required target API 36 for new apps and for updates since 2026-08-31** (extension requests closed 2026-11-01). Targeting API 35 keeps an *existing* listing *available*, but you cannot ship an **update** with it. So the MAUI 10 / API 36 step is not a later nice-to-have — it is a **release blocker** for the update path this migration exists for (see `CLAUDE.md`: Play console work is out of scope, but the build must be *capable* of it). ⚠️ *Unverified in this session*: the web was unreachable while Stage 1 was written, so the date comes from the research pass, not from a live read of the Play policy page. Before you act on it, confirm it in the Play Console ("Target API level" notice for your app) — that page is authoritative and specific to your release.*
- **.NET 8 and .NET 9 are both past their support end by now (late 2026)** and .NET 10 is the current LTS; the exact dates were not verifiable offline, so check [the .NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core) if you need to quote them. The practical point stands either way: MAUI 9 is a migration *through*, not *to*.

Recommended new row in the plan: **Stage 5b — MAUI 10 / API 36 bump** (TFM line + workloads + platforms, then re-run the Stage 1 and Stage 3 device checks, and look at edge-to-edge on Android 16 for the widget's `RemoteViews`).

### H4 D1–D7 as taken during Stage 1

| | answer actually taken |
|---|---|
| **D1** | target SDK **35** for now (highest installed platform); see H3 — API 36 is needed before any Play update. |
| **D2** | culture init **not added yet**: `Platforms/Android/MainApplication.cs` carries a comment block describing exactly what to add at Stage 4. Nothing changes on device in Stage 1. |
| **D3** | **the premise was wrong in my favour**: `MainPage.xaml:6` really is `android:TabbedPage.ToolbarPlacement="Bottom"` — the shipping app has a **bottom** tab bar. MAUI's `TabbedPage` still honours the same `PlatformConfiguration` attribute, so the Shell conversion in Stage 5 item 1 is **unnecessary**: `MainPage` ports as a `TabbedPage` and keeps the attribute. Stage 5 item 1 becomes a visual check, not a restructure. |
| **D4** | `CLAUDE.md` exists and is being maintained with corrected facts. |
| **D5** | dead code confirmed dead in both places (commented-out block in `MainPage.xaml.cs`, whole file `MainPage.XamlView.xaml.cs`) → `MainPage.XamlView.xaml*` dropped at Stage 2 as planned. |
| **D6** | root namespace stays **`Sahkonhinta_App`** (the C# namespace of the legacy shared project), even though the folder/project is ASCII `SahkoSpot`. The Stage 1 scaffold code is already written in `Sahkonhinta_App`, so the legacy XAML `x:Class` values survive the `git mv` unchanged. |
| **D7** | **revised at Stage 1** (was: "deferred to Stage 3, keep the template splash"): the template's `MauiSplashScreen`/`Resources/Splash` **and** the `presplash` idea both go away at Stage 3. Verified against the actual legacy project: **there is no `presplash` file anywhere** — the plan's Stage 3 row named a file that does not exist. The legacy app has no splash image at all: its launch screen is `MainTheme`'s `android:windowBackground` = `@color/colorPrimaryDark`. See D8. The template **icon** assets (`MauiIcon`, `@mipmap/appicon`) still stay until Stage 3 replaces them with the legacy mipmaps. |
| **D8** | **new decision, from the F13 verification** — Stage 3's activity theme: `MainTheme.NoActionBar`, not `MainTheme` and not `Maui.SplashTheme`. Reason: the aar aliases `MainTheme`/`MainTheme.Base` chain to `Maui.MainTheme`, **which keeps an action bar**, and MAUI's `TabbedPage`/page handlers draw their own app bar → two top bars. Stage 3 copies the legacy `styles.xml` verbatim (the palette `<item>`s survive, because the app's `MainTheme` overrides the aar's alias) **and adds** an explicit `<style name="MainTheme.NoActionBar" parent="MainTheme">` carrying the five NoActionBar items MAUI's own alias uses (`windowActionBar=false`, `windowNoTitle=true`, `windowActionModeOverlay`, `actionModeBackground`, `actionModeStyle`), then sets `[Activity(Theme = "@style/MainTheme.NoActionBar")]`. The chain still reaches `Maui.MainTheme` in `values-v35`, so MAUI's `windowOptOutEdgeToEdgeEnforcement` (= `maui_edgetoedge_optout` = true) is inherited — which is what keeps today's insets working under `targetSdk` 35. USER CHECK on device: exactly one top bar, no letterboxing, nav bar in `colorPrimaryDark`. If VS injects a theme of its own into the merged manifest (check `aapt dump xmltree … AndroidManifest.xml` for an `application android:theme`), the explicit activity `Theme` still wins. |

### H5 What Stage 1 actually contains (19 files)

- `SahkoSpot.csproj` — single TFM `net9.0-android35.0`; `ApplicationId=com.companyname.s_hk_hinta_app`, `ApplicationTitle=SähköSpot` (the launcher name the legacy activity label produced; the legacy *application* label `SähköSpot.Android` was always overridden by it), `ApplicationVersion=2`, `ApplicationDisplayVersion=1.1` (the plan's Stage 1 values); `RootNamespace=Sahkonhinta_App`; packages `Microsoft.Maui.Controls $(MauiVersion)`, `Newtonsoft.Json 13.0.1` (same version as legacy), `Microsoft.Extensions.Logging.Debug`. The AndroidX.Core/Lifecycle pins are deliberately **not** carried.
- `Platforms/Android/AndroidManifest.xml` — no `package`/`versionCode`/`versionName`/`<uses-sdk>` (verified against `Xamarin.Android.Common.targets`: `_AndroidPackage=$(ApplicationId)`, `_ApplicationLabel=$(ApplicationTitle)`, `_AndroidVersionName=$(ApplicationDisplayVersion)`, `_AndroidVersionCode=$(ApplicationVersion)`). Carries `installLocation="auto"` and the four legacy `uses-permission` entries; widget receiver entries arrive in Stage 3 as attribute-driven ones.
- `MainPage.xaml(.cs)` — deliberately **not** the template's Hello-World: it is a diagnostic page that prints the package id, `versionName`/`versionCode`, the device API level plus the installed APK's `minSdk`/`targetSdk`, the POST_NOTIFICATIONS grant, both settings keys read through MAUI's `Preferences`, **and** the same file read through the raw Android `SharedPreferences` API (file name, every `key = value`, and which native type — float/long/int/boolean/string — each key is readable as). That makes the F1/F5/F8 questions decidable from one launch instead of six, and the type probe is what catches the one failure mode F1 does not: same file, different stored type.
- `MauiProgram.cs`, `App.xaml(.cs)`, and a temporary `AppShell.xaml(.cs)` — the Shell exists only so Stage 1 runs; Stage 2 replaces it with the `TabbedPage` (`MainPage = new MainPage()`), because `TabbedPage` throws when Shell is active.
- `Sähköhinta App.sln` — hand-edited: one `Project(...)` entry (type GUID `FAE04EC0-…`, MAUI is SDK-style but VS lists it fine) + 18 configuration lines mapping all six solution configurations to `Any CPU`. No `NestedProjects` section. Legacy projects untouched.
- Template `Resources/{AppIcon,Fonts,Raw,Splash,Styles}` stay (D7); iOS/MacCatalyst/Windows/Tizen platform folders and `dotnet_bot.png` are deleted; no `Platforms/Android/Resources/values/styles.xml` yet (Stage 3 owns the `MainTheme` merge, F13).

MAUI 9 API facts recorded for Stages 2–3: `Microsoft.Maui.Storage.Preferences` is **static** (`Get/Set/ContainsKey/Remove`, plus a `sharedName` overload); there is no `Preferences.Default` property, which is why the planned `SettingsStore` wrapper is the right place for the 1.7.3↔MAUI differences. `DeviceInfo` is `Microsoft.Maui.Devices`, `AppInfo` is `Microsoft.Maui.ApplicationModel`, and `DisplayAlert`/`DisplayActionSheet` become `DisplayAlertAsync`/`DisplayActionSheetAsync`.

### H6 What to run for the Stage 1 USER CHECK

1. Open `Sähköhinta App.sln` in the updated VS, select **SahkoSpot** as startup project, `Debug|Any CPU`, device SM-A576B, F5 (the first build pulls the MAUI packs).
2. Read the on-screen values: package id `com.companyname.s_hk_hinta_app`, versionName `2 (2)`, targetSdk 35, and the two settings keys — `TaxPercentage: 1.23` / `SpotProvision: 0.37` with `stored natively as double (compatible)` is the pass condition for F1/F8.
3. Then the Part F commands: `run-as … ls shared_prefs`, the `cat` of the settings XML (compare byte-for-byte with the pre-install snapshot), `aapt dump badging` of the MAUI APK (expect `package: name='com.companyname.s_hk_hinta_app' versionCode='2' versionName='2' targetSdkVersion='35' compileSdkVersion='35'`), and `dumpsys package … | Select-String versionCode|targetSdk`.
4. If the install fails with `INSTALL_FAILED_UPDATE_INCOMPATIBLE`, that is the F2 signing mismatch: either build with the Play signing config, or uninstall the Play build, re-seed the settings with the Part F `am start` + UI steps and re-run Stage 1's check knowingly (settings will have been wiped once — record it).

No `msbuild`/`dotnet build` was run by the agent at any point (ground rule 1).
