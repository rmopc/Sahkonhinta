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

### F4 ✅ ~~bottom tab placement has no equivalent~~ — **corrected during Stage 1: it does, and Stage 2 keeps it**

The original finding was wrong. `android:TabbedPage.ToolbarPlacement="Bottom"` (`MainPage.xaml` lines 5–6) survives MAUI with a **one-line namespace change**:

- `Microsoft.Maui.Controls.xml` (MAUI 9.0.111, `lib/net9.0-android35.0`) contains `Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific.TabbedPage.ToolbarPlacementProperty` plus `Get/SetToolbarPlacement` — the same attached-property shape as Xamarin.Forms.
- The upstream sample at tag `9.0.111`, `src/Controls/samples/Controls.Sample/Pages/PlatformSpecifics/Android/AndroidTabbedPageSwipePage.xaml`, writes exactly the XAML we need:

  ```xml
  xmlns:android="clr-namespace:Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific;assembly=Microsoft.Maui.Controls"
  android:TabbedPage.ToolbarPlacement="Bottom"
  ```

- The mechanism is intact: `src/Controls/src/Core/Platform/Android/TabbedPageManager.cs:85` — `IsBottomTabPlacement => Element.OnThisPlatform().GetToolbarPlacement() == ToolbarPlacement.Bottom` — and line 139 ff. then builds a `BottomNavigationView` instead of a `TabLayout` in an `AppBarLayout`.

So the legacy line 5 is rewritten to the `Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific` clr-namespace and line 6 is kept **character-for-character**. No Shell conversion, no visual regression (decision **D3**).

Ground truth for what the tab bar looks like today: `Screenshot_20230109-145613.jpg` at the repo root — `HINNAT | ASETUKSET` sit at the **bottom**, and there is **no** native ActionBar anywhere in the window (the big `SähköSpot` heading is page content, it starts at the very top). That screenshot is what settles D8.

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

**D1 outcome (Stage 1, 2026-12-04): B, one band down.** The only workload on this machine is `android 35.0.78` / `maui-windows 9.0.111` (.NET SDK 9.0.321 — the old 8.0.204 was removed by a VS update), so Stage 1 is `net9.0-android35.0` + `SupportedOSPlatformVersion 31.0` = **minSdk 31, targetSdk 35**, i.e. the legacy minSdk is preserved exactly and the target moves 34 → 35. The MAUI 10 / `net10.0-android36.0` step could not be installed here at all (see Part H addendum), so it is now **Stage 5b** and a release blocker before Stage 6, because Google Play has required target API 36 for updates since 2026-08-31.

**Edge-to-edge is not a Stage 3 problem — MAUI 9 already opts out (verified in `Microsoft.Maui.aar`).** `res/values/attr.xml` declares `maui_edgetoedge_optout`, `Maui.MainTheme.Base` sets it to `true` with the comment *"For .NET 9 we optout of edge to edge enforcement by default"*, and `res/values-v35/styles.xml` maps it onto the platform attribute:

```xml
<style name="Maui.MainTheme" parent="Maui.MainTheme.Base">
  <!-- Opt out of Edge to Edge for Android 35+ -->
  <item name="android:windowOptOutEdgeToEdgeEnforcement">?attr/maui_edgetoedge_optout</item>
</style>
```

That only applies to a window whose theme derives from `Maui.MainTheme` — which is exactly what `MainTheme`/`MainTheme.NoActionBar`/`Maui.SplashTheme` do (F13). So targetSdk 35 keeps the legacy layout metrics, and Stage 5b's edge-to-edge work is one theme item (`<item name="maui_edgetoedge_optout">false</item>` to opt back in, or keep `true` while it stays legal) plus re-checking the status/nav-bar colours.

> **Corrected by H11 (2026-12-04):** that sentence is only true while the TFM stays at API 35 **and** the framework is MAUI 9. At MAUI 10 the framework calls `WindowCompat.SetDecorFitsSystemWindows(false)` itself, and at targetSdk 36 the Android platform ignores `windowOptOutEdgeToEdgeEnforcement` entirely. Stage 5b's edge-to-edge work is therefore *not* one theme item — see Part H, H11 §2.

### F6 ⚠️ The culture instruction in the plan is self-contradicting, and the fix changes visible output

`MainActivity.SetLocale()` (lines 47–56) only sets the culture **of the UI thread**. Today the widget worker, the notification and the status-bar icon run on WorkManager threads, where `CurrentCulture` is not fi-FI. So:

- `PriceWidgetProvider.ApplyWidgetData` formats "Nyt {price:F2} c/kWh" → today a **dot** decimal, after the fix a **comma**.
- `NotificationHelper.CreateStatusBarIcon` draws `CurrentPrice.ToString("F2")` into the status-bar bitmap → the comma descends below the baseline, changing how that tiny icon looks.

The plan says both "keep the culture setup exactly as is" and "also set `DefaultThreadCurrentCulture/UICulture`". Decide (decision **D2**); the honest framing in the commit message is "this is a behaviour fix, not a mechanical port". Placement matters more than the plan suggests: set it in `Platforms/Android/MainApplication.cs` → `OnCreate` (earliest code in *every* process start, including widget-only and boot starts), not only in `MainActivity`.

## F7 🔎 `Color.R/G/B/A` are 0–1 doubles in Xamarin.Forms, and 0–1 floats in MAUI

MainPage.xaml.cs lines 469 and 485 use `new Color(barColor.R, barColor.G, barColor.B, 0.28 / 0.85)`. I checked the Xamarin.Forms source: `R/G/B/A` return 0–1 (not bytes), and the double constructor expects 0–1. MAUI's `Microsoft.Maui.Graphics.Color` is the same convention (floats 0–1). So those two lines port unchanged — no byte/float trap. Two real caveats: MAUI's `Color` is a **class**, not a struct (so `Color.Default` is gone, and a `Color` field can be `null`), and `Color.FromHex(...)` (lines 432–435, 636–639) may be spelled differently in MAUI — try `Color.FromArgb("#34D399")` first; if the compiler objects, use whatever hex parser MAUI 10 exposes. This is a five-site, compile-driven fix; note it in the Stage 2 commit message.

**Settled at Stage 1 (no guessing needed).** `Microsoft.Maui.Graphics` 9.0.111 is on this machine (`C:\Program Files\dotnet\library-packs\Microsoft.Maui.Graphics.9.0.111.nupkg`) and its `Color` still has `public static Color FromHex(string)`, marked `[Obsolete("Use FromArgb instead.")] => FromArgb(hex)`. Reading the parser (`FromArgb(ReadOnlySpan<char>)`) confirms it accepts `#RGB`, `#ARGB`, `#RRGGBB` and `#AARRGGBB` — the same grammar and the same channel order as Xamarin.Forms' `Color.FromHex`, and the app only ever passes 6-digit `#RRGGBB`. **Stage 2 therefore keeps `Color.FromHex` verbatim** (a warning, zero diff); the rename to `FromArgb` is a Stage 5 tidy-up (the rename landed 2026-12-19: all 7 sites now call `Color.FromArgb`; see the dated bullet in the expected-warning census). `WithAlpha(float)` exists too if it is ever wanted.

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

### F10 🔎 `Xamarin.AndroidX` pins must not be carried into MAUI — and `Work.Runtime` 2.9.0 is still the right reference

The old Android csproj pins `Xamarin.AndroidX.Core 1.12.0.3`, `…Lifecycle.* 2.6.2.3` and `…Work.Runtime 2.9.0`. MAUI pulls much newer transitive AndroidX versions; keeping those pins produces **NU1605 package-downgrade errors**. In the MAUI csproj reference only `Xamarin.AndroidX.Work.Runtime`.

**Verified asset-group story (nuspecs read from nuget.org on 2026-12-04, packages cached in `%TEMP%\opencode\nuget`):**

| Work.Runtime version | asset groups | note |
|---|---|---|
| 2.9.0 (the legacy pin) | `MonoAndroid12.0`, `net6.0-android31.0`, `net7.0-android33.0` | still resolves for `net9.0-android35.0` through the `net7.0-android33.0` group, and **is already in this machine's NuGet cache** → offline-safe, identical to what the legacy app runs |
| 2.11.0 | `net8.0-android34.0`, `net10.0-android36.0` | needs a new download |
| **2.11.2.1** | adds a **`net9.0-android35.0`** group | the version that natively matches this TFM; pulls `Xamarin.AndroidX.Core 1.19.0.1`, `Room.Runtime 2.8.4.3`, `Kotlin.StdLib 2.4.0.1` |
| 2.12.0 | `net10.0-android36.0` only | for Stage 5b (MAUI 10) |

Stage 3 therefore keeps **2.9.0** (zero new downloads, identical runtime behaviour), and Stage 5b moves to the 2.11.2.1-or-2.12 line together with the MAUI 10 bump. `dotnet add package Xamarin.AndroidX.Work.Runtime --version 2.11.2.1` if a build-time resolution problem ever appears. MAUI 9's own `Microsoft.Maui.Core` targets declare no Work dependency at all, so nothing in MAUI competes with it.

### F11 🔎 `Microsoft.CSharp` is a netstandard2.0-only dependency

Both old csprojs reference it because `netstandard2.0` needs it for `dynamic` (heavily used in `MainPage` and `PriceDataService`). On `net10.0-android` it is built in → **drop the package reference**. Do not "port" it.

### F12 🔎 Three csproj properties disappear, and one legacy permission is dropped

- `AndroidHttpClientHandlerType=Xamarin.Android.Net.AndroidClientHandler` — **corrected during Stage 1**: the property *does* still exist in .NET for Android 9. Verified on this machine in `C:\Program Files\dotnet\packs\Microsoft.Android.Sdk.Windows\35.0.78\`: `targets\Microsoft.Android.Sdk.DefaultProperties.targets` line 10 defaults it to `Xamarin.Android.Net.AndroidMessageHandler`, `tools\Xamarin.Android.Common.targets` line 456 validates it (`_CheckAndroidHttpClientHandlerType`) and line 1750 passes `HttpClientHandlerType=@(…)` to the ACW generator. What changed is only that Xamarin.Forms-era projects had to *set* it, while .NET for Android now sets a better default (native TLS via `UseNativeHttpHandler=true`). The MAUI project therefore does **not** set it, and the `PriceDataService.cs` comment (lines 34–39) is rewritten to say what is really true. If bit-exact legacy HTTP behaviour is ever needed (a TLS-stack difference shows up in the Stage 2 network check), the one-line fallback is `<AndroidHttpClientHandlerType>Xamarin.Android.Net.AndroidClientHandler</AndroidHttpClientHandlerType>` in `SahkoSpot.csproj`.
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

- MAUI's own `Maui.MainTheme.Base` also *reads* `@color/colorPrimary|colorPrimaryDark|colorAccent`, which is why the VS template generates `Platforms/Android/Resources/values/colors.xml` with exactly those three names. Verified in `Microsoft.Maui.aar` → `res/values/colors.xml`, the library's own defaults are the old Xamarin.Forms brand values (`#2c3e50`, `#1B3147`, `#3498db`), plus `colorActionMenuTextColor` and `maui_splash_color`. **Because the legacy `colors.xml` already defines `colorPrimary`/`colorPrimaryDark`/`colorAccent` with the Aurora values (`#0D1224`/`#04060C`/`#38BDF8`), it can move to MAUI verbatim** — the app's resource values simply override the library's. The one hard rule is that a project may only define each name once, so Stage 3 must **replace** the template's `colors.xml` with the legacy one, not sit next to it (duplicate-resource link error). The Stage 1 scaffold already carries the Aurora values for those three names, so the Stage 1 build shows the right colours.
- ⚠️ But **`MainTheme`/`MainTheme.Base` chain to `Maui.MainTheme`, which has an action bar** (`Maui.MainTheme.NoActionBar` is the style that sets `windowActionBar=false` + `windowNoTitle=true`). MAUI's own template runs the activity on `Maui.SplashTheme` → `Maui.MainTheme.NoActionBar`. An activity theme that keeps an ActionBar therefore gives you **two top bars** on top of MAUI's own page chrome. See F20 + D8 for the fix Stage 3 applies.

### F14 🔎 `dynamic` + Release trimming is the one Release-only hazard

`dynamic` is only in `MainPage.xaml.cs` — the two `currentPriceDataToday/Tomorrow` fields (L34-35) and `DrawChart(dynamic priceData)` (L396). `Services\PriceDataService.cs` is strongly typed (`JObject`/`JArray` throughout, verified), and the reflection-based JSON is in the **widget**: `JsonConvert.DeserializeObject<List<Services.Price>>` / `<WidgetData>` and `SerializeObject` in `Platforms\Android\PriceWidgetProvider.cs` (L291-301, L399, L418). MAUI's Release defaults do trim **and** AOT-compile (H17 — the earlier "framework-only trimming, no AOT" note here was wrong), but `TrimMode=partial` roots the public members of non-trimmable assemblies and every POCO involved lives in `SahkoSpot.dll`, so this is expected to be fine. If Release misbehaves where Debug works, suspect `dynamic` first and fix by typing the tokens as `JToken`/`JArray`. Keep this in the Stage 6 notes; do not pre-emptively rewrite.

### F15 🔎 Housekeeping the plan asks for is already done — and one target does not exist

There is no `UpgradeLog*.htm`, and no stale `obj/Debug/net10.0-android` (the Android project's `obj/Debug` holds only `130`, `lp`, `stamp`, `TempPE` and v13.0 caches). There is **no `CLAUDE.md` in the repository at all**, so Stage 7's "update CLAUDE.md (Technology Stack, Build, Common Commands)" has nothing to update — decision **D4** (recommend: write a short one in Stage 7).

### F16 🔎 `Widget…Prefs` and the tercile palette

- The widget's own cache lives in a **named** container, `SahkoHintaWidgetPrefs` (`PriceWidgetProvider.cs` lines 24, 99, 115), accessed through raw `context.GetSharedPreferences` — completely untouched by the Essentials→MAUI Preferences swap. Good news: the widget's cached prices survive the migration too.
- The mint/amber/rose palette and `GetTercileBounds`/`GetPriceColor` exist **twice** (`MainPage.xaml.cs` 622–640, `PriceWidgetProvider.cs` ~530–556) and can drift. Optional Stage 5b: one shared helper used by both. Not during the migration.

### F17 🔎 Implicit usings: MAUI *removes* the Android ones, so the moved platform files keep their explicit `using`s

Verified on this machine from the MAUI 9.0.111 build task package and the Android SDK pack:

- `Microsoft.Maui.Controls.Globs.props` (in `Microsoft.Maui.Controls.Build.Tasks`) adds 18 `Using` items: `Microsoft.Maui`, `Microsoft.Maui.Controls`, `Microsoft.Maui.Controls.Hosting`, `Microsoft.Maui.Controls.Xaml`, `Microsoft.Maui.Hosting`, `Microsoft.Maui.Dispatching`, `Microsoft.Maui.Graphics`, `Microsoft.Extensions.DependencyInjection`, and the Essentials-equivalent set (`Microsoft.Maui.Accessibility`, `.ApplicationModel` (+`.Communication`, `.DataTransfer`), `.Authentication`, `.Devices`, `.Devices.Sensors`, `.Media`, `.Networking`, `.Storage`).
- `Microsoft.Android.Sdk.Windows\35.0.78\Sdk\AutoImport.props` lines 19–23 adds `Android.App`, `Android.Widget` and `Android.OS.Bundle` (alias `Bundle`), each with `Platform="Android"` metadata.
- `Microsoft.Maui.Controls.Build.Tasks.After.targets` line 12 then runs `<Using Remove="@(Using->HasMetadata('Platform'))" />` — **the Android implicit usings are taken away again.**

Consequences for the migration:

1. `Platforms/Android/*.cs` needs explicit `using Android.App;` / `Android.Content.PM;` / `Android.Content;` / `Android.OS;` etc. The legacy files already have them, so Stage 3's `git mv` is genuinely "attributes stay, imports stay". This is also why the MAUI template's own `MainActivity.cs` and `MainApplication.cs` spell out `Android.App`, `Android.Content.PM`, `Android.OS`, `Android.Runtime`.
2. `MauiAppCompatActivity` and `MauiApplication` need **no extra import**: the MAUI source puts them in `namespace Microsoft.Maui` (`src/Core/src/Platform/Android/MauiAppCompatActivity.cs`), which is one of the 18 implicit usings.
3. `Resource` (the Android resource id class) is generated into the *app's root namespace* — with D6 that is `Sahkonhinta_App.Resource`, which is why `using Resource = global::Sahkonhinta_App.Resource;` is the correct alias in the moved files (the template's own comment says `MyCompany.MyApplication.Resource`).

### F18 🔎 `Microsoft.Maui.Storage.Preferences` in MAUI 9: same default container as Xamarin.Essentials 1.7.3, and the container overloads exist

`Microsoft.Maui.Essentials.xml` (the MAUI 9.0.111 doc, `lib/net9.0-android35.0`) exposes `Preferences.Get/Set/ContainsKey/Remove/Clear` as **static** methods — and, contrary to what an earlier revision of this file claimed, **also** a `Preferences.Default` property (`P:Microsoft.Maui.Storage.Preferences.Default`, "the default implementation for static usage of this API", typed `IPreferences`) **and** the optional-container overloads: `Get``1(key, value, container)`, `Set``1(key, value, container)`, `ContainsKey(key, container)`, `Remove(key, container)`, `Clear(container)`. So the planned `SettingsStore` (which reads the legacy `<package>.xamarinessentials` container through those overloads) compiles against MAUI 9 as written.

IL instruction counts over the prefs API in both assemblies are identical: 1 × `GetDefaultSharedPreferences`, 1 × `PutFloat`, 1 × `GetFloat`, 3 × `GetInt`, 2 × `GetLong` — the same default container, the same `float` storage for `double` values. That is F1's mechanism, now confirmed from the shipped binaries rather than from documentation.

### F19 ⚠️ In MAUI the app is created **inside** `base.OnCreate`, so the legacy `SetLocale()` ordering breaks

`MainActivity.OnCreate` today reads: `base.OnCreate()` → `SetLocale()` → `Forms.Init` → `LoadApplication(new App())` (legacy lines 19-23). The culture is set **before** any page is built.

`MauiAppCompatActivity.OnCreate` (verified against the MAUI 9.0.111 source) does the whole startup itself: `PlatformMauiAppCompatActivity.OnCreate(...)` creates the `MauiApp` (`MauiProgram.CreateMauiApp()`), the window, and sets its content. So in the ported activity a `SetLocale()` that stays where it is would run **after** `App`/`MainPage` construction — culture-sensitive work done while building the UI (price/kWh/currency strings in the HINNAT list) would render in the default culture instead of `fi-FI`. That is a silent, visible regression the plan did not anticipate.

Fix at Stage 4, keeping decision D2's "UI-thread scope only" intent:

1. Set the culture in `MauiProgram.CreateMauiApp()` — it runs on the UI thread inside `base.OnCreate`, before `App` is constructed:
   `CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo("fi-FI");`
   (not `DefaultThreadCurrentCulture`, which is process-wide for every thread that starts afterwards, i.e. the WorkManager worker too — that is exactly the behaviour change D2 rejects).
2. Keep `MainActivity.SetLocale()` verbatim (it costs nothing and keeps the diff honest), but move the call **before** `base.OnCreate(savedInstanceState)` and add a comment saying why the order matters here.

Do **not** put it in `MainApplication.OnCreate` with `DefaultThreadCurrentCulture`: that re-cultures the WorkManager thread and changes the widget's number formatting (F6), which is a visible change to a widget the user already has placed.

> **Correction (2026-12-07, code review):** the mechanism sentence above is wrong. `MauiProgram.CreateMauiApp()` does not run inside the activity's `base.OnCreate` — with a `[Application]` class it runs from `MainApplication.OnCreate` at **process start**, on the main thread. The Stage 4 code (plain `CurrentCulture`/`CurrentUICulture` in `MauiProgram`) is unaffected — it still never touches other threads, so the `DefaultThreadCurrentCulture` warning above stands — but the pin now applies to **every** process, including widget-only and boot-receiver processes. The legacy app had no `[Application]` class, so those processes formatted with the *device* locale: on a non-Finnish device the widget's decimal separator now differs from the shipped build. On the fi-FI test device (and the app's actual audience) the two are identical, so the Stage 4 USER CHECK is unaffected. The `MauiProgram.cs` comment carries the same correction.

---

### F20 🔎 How the MAUI 9 theme actually reaches the activity — and why the legacy `@style/MainTheme` is the right answer

Evidence: the merged theme resources of the MAUI 9.0.111 `Microsoft.Maui.aar` (`res/values/styles.xml` + `res/values-v35/styles.xml`, extracted from `C:\Program Files\dotnet\library-packs\Microsoft.Maui.Core.9.0.111.nupkg`; pretty-printed copy at `%TEMP%\opencode\aar_styles.txt`).

- `Maui.MainTheme.Base` parents `Theme.MaterialComponents.DayNight` and carries the palette hooks: `colorPrimary` / `colorPrimaryDark` / `colorAccent` / `actionMenuTextColor` **read from `@color/…`** (aar defaults `#2c3e50` / `#1B3147` / `#3498db` / `#FFFFFF`, all overridden by our `colors.xml`), `android:textColorHighlight`, and `colorControlActivated` = `@style/Widget.Maui.BottomNavigationView`.
- `Maui.MainTheme` = Base + `android:statusBarColor` = `?attr/colorPrimaryDark` + **`android:windowOptOutEdgeToEdgeEnforcement` = `@bool/maui_edgetoedge_optout` (true)** + `android:windowSplashscreenContent` = `@style/maui_splash` (false unless `Maui.SplashTheme` is in play). The v35 values file is where the edge-to-edge item and `android:windowBackground` live.
- `Maui.MainTheme.NoActionBar` = `Maui.MainTheme` + `windowActionBar=false` + `windowNoTitle=true` + `windowActionModeOverlay=true` + `actionModeBackground` / `actionModeStyle`.
- **Compatibility aliases for the Xamarin.Forms migration** (this is what makes F13 work): `MainTheme` → `MainTheme.Base` → `Maui.MainTheme`; `MainTheme.NoActionBar` → `MainTheme.Base.NoActionBar` → `Maui.MainTheme.NoActionBar`; `AppTheme` → `AppTheme.Base`; `AppTheme.NoActionBar` → `Maui.MainTheme.NoActionBar`; `Maui.SplashTheme` = `Maui.MainTheme.NoActionBar` + `windowSplashScreenBackground` / `windowSplashScreenAnimatedIcon` + `maui_splash=true`.
- **How the theme reaches the activity:** `PlatformMauiAppCompatActivity.initializeMauiProgram` walks `windowSplashscreenContent` → `windowSplashScreenAnimatedIcon` → `windowBackground`, and calls `setTheme(Maui_SplashTheme)` **only when it finds `maui_splash = true`**. Anything else — including a legacy `Theme = "@style/MainTheme"` — is used exactly as declared. So MAUI never re-themes our activity behind our back, and `Resources/Styles/Colors.xaml` / `Shell.NavigationBar*` have nothing to do with the native window chrome.
- **Action-bar ground truth** (`Screenshot_20230109-145613.jpg`, checked by pixel rows): the shipping app has **no ActionBar** — the `SähköSpot` heading sits directly under the status bar — and the `HINNAT | ASETUKSET` strip is at the **bottom**. So the legacy `MainTheme.Base` (from `Xamarin.Forms.Platform.Android`) suppressed the action bar; its exact definition is not on this machine (no Xamarin.Forms.Platform.Android nupkg or `.aar` is cached anywhere), and the screenshot makes that moot.

**Consequence for Stage 3** (see the revised D8): keep the style *name* `MainTheme` and the `Theme="@style/MainTheme"` references byte-identical to the legacy app, and change exactly one thing in the moved `styles.xml` — its parent, from `MainTheme.Base` (which would alias to the action-bar-keeping `Maui.MainTheme`) to **`Maui.MainTheme.NoActionBar`**. No `Maui.SplashTheme` (D7: there is no splash asset), no extra style, and the edge-to-edge opt-out is still inherited.


---

## Part B - Decisions I need before Stage 0

| # | Question | My recommendation |
|---|---|---|
| **D1** | targetSdk: accept MAUI 10's API level, or pin a platform band in the TFM? | **Settled at Stage 1** — pinned by the workload band, not by hand: `net9.0-android35.0` (the only MAUI band on this machine) gives minSdk 31 / targetSdk 35. MAUI 10 / API 36 became **Stage 5b**, a release blocker (Play needs target 36 for updates since 2026-08-31). See F5. |
| **D2** | Culture: thread-local (today's behaviour) or process-wide? | **Settled at Stage 1** — keep the legacy shape: the culture is set on the UI thread only (`MainActivity`/`SetLocale` + the MAUI page init), not process-wide in `MainApplication`. A process-wide `CultureInfo.DefaultThreadCurrentCulture` in `MainApplication.OnCreate` would also change the widget worker thread's formatting and is not needed for parity. Stage 4 does it in `MainActivity` (and re-checks the widget's decimal comma there anyway, because the worker has always had its own culture handling). |
| **D3** | Bottom tab bar: keep `TabbedPage` (top bar) or convert to Shell `TabBar` now? | **Settled at Stage 1** — keep `TabbedPage`; the bottom placement is a *platform-specific* attribute (`android:TabbedPage.ToolbarPlacement="Bottom"`, `MainPage.xaml` line 6) that MAUI 9 still honours, so the current bottom tab bar is preserved with no Shell work. Shell stays off (`AppShell.xaml` is deleted at Stage 2, because `TabbedPage` throws when Shell is active). |
| **D4** | `CLAUDE.md` doesn't exist — create it in Stage 7? | **Settled at Stage 1** — it now exists (`CLAUDE.md`, written before Stage 1's commit) with the toolchain facts, the never-change ID table and the ground rules. Stage 7 only refreshes it. |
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
    MainApplication.cs                 (template; stays untouched — F19)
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
| ➕ `MauiProgram.cs` | `MauiApp.CreateBuilder()` + `UseMauiApp<App>()`; `ConfigureFonts` with the six aliases (Stage 2 fills it in); the `fi-FI` culture line per D2/**F19** lands here in Stage 4. |
| ➕ `Platforms/Android/MainApplication.cs` | template version, and it stays untouched afterwards — the culture does **not** go here (**F19**: `DefaultThreadCurrentCulture` would also cover the WorkManager worker and change the widget's number formatting). |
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
- **MainPage.xaml**: xmlns swap **only** — `xmlns:android` and `android:TabbedPage.ToolbarPlacement="Bottom"` **stay** (F4/D3 corrected: MAUI 9 ships
  `Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific.TabbedPage` with `SetToolbarPlacement`/`ToolbarPlacement`/`ToolbarPlacements`, and the
  XAML attached-property parser matches `android:` to the `Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific` namespace, so the same attribute
  name works unchanged). Everything else — `Frame` (11 uses, counted by tag census in both trees, H12), `ListView` (2), `ResourceDictionary`, `LinearGradientBrush` in styles and `Setter.Value`,
  `Span`, `CharacterSpacing`, `StringFormat`, `StaticResource` — exists in MAUI XAML. `Frame` and `ListView` are obsolete **with warnings only**; keep them,
  migrate to `Border`/`CollectionView` later.
- **MainPage.xaml.cs**: `using Xamarin.Forms;` → `using Microsoft.Maui.Controls;`; add `using Microsoft.Maui.Graphics;` (for `Color`) and
  `using Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific;` (for the tab-placement call). Line 66 `Device.BeginInvokeOnMainThread(...)` →
  `Dispatcher.Dispatch(async () => …)`. `DisplayAlert` at lines 85, 90, 341, 348 → **`DisplayAlertAsync`**: MAUI 9 already renamed them (verified by
  reflection over `Microsoft.Maui.dll`: `Page` exposes `DisplayAlertAsync` and no `DisplayAlert`, and `Shell` exposes
  `DisplayActionSheetAsync`/`DisplayToastAsync`), so this is not a MAUI 10 item. `IsVisible`, `ItemsSource`, `Placeholder` and `Width` carry over;
  `Application.Current.MainPage` is `[Obsolete]`-but-working, and `Application.Current.MainPage.Width` is still the page width — kept verbatim.
  `Color.FromHex` (432–435, 636–639) exists verbatim in `Microsoft.Maui.Graphics.ColorExtensions`, so it is **not** rewritten (F7 refined: the 0–1
  double→float change affects `Color(Color,Color,Color)`/`.R/.G/.B`, not `FromHex`). Lines 469/485 need no change (F7). Lines 38–51 and 325/355 → `SettingsStore`.
- **➕ Locale pin (D2, done here instead of Stage 4)** — `MauiProgram.CreateMauiApp()` sets `CultureInfo.CurrentCulture`/`CurrentUICulture` to `fi-FI`
  before the builder, and `MainActivity.SetLocale()` runs before `base.OnCreate()`. Deliberately **no** `DefaultThreadCurrent(UICulture)`: the WorkManager
  worker and widget provider run in this same process, and their number formatting must keep following the device locale exactly as it did before.
  (This is the F6 fix: the legacy `MainApplication` did **not** set the culture, so with the legacy process default the price strings were not in fi-FI.)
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

Executed as **copies, not `git mv`** (D12): the legacy project must stay buildable until Stage 7, so
`git mv` would break it. The template's `Platforms/Android/MainActivity.cs` and `AndroidManifest.xml`
were overwritten in place rather than deleted-and-moved, which is why they show as `M` and the four
ported code files show as new files.

| Action | From → To |
|---|---|
| 🔀 | `…App.Android/MainActivity.cs` → `SahkoSpot/Platforms/Android/MainActivity.cs` |
| 🔀 | `…App.Android/PriceWidgetProvider.cs` → `SahkoSpot/Platforms/Android/` |
| 🔀 | `…App.Android/WidgetUpdateService.cs` → `SahkoSpot/Platforms/Android/` |
| 🔀 | `…App.Android/NotificationHelper.cs` → `SahkoSpot/Platforms/Android/` |
| 🔀 | `…App.Android/Resources/layout/widget_layout.xml` → `…/Platforms/Android/Resources/layout/` |
| 🔀 | `…/Resources/drawable/*.xml` (5) → `…/Resources/drawable/` |
| 🔀 | `…/Resources/xml/widget_info.xml` → `…/Resources/xml/` |
| 🔀 | `…/Resources/values/{styles,strings}.xml` → `SahkoSpot/Platforms/Android/Resources/values/` (`strings.xml` verbatim, `styles.xml` with the D8 parent change below) |
| 🔀 | `…/Resources/values/colors.xml` — **not copied**: its values were already merged into the Stage-1 `values/colors.xml` (F13), and two `colors.xml` in one resource dir is a duplicate-resource error |
| 🔀 | `…/Resources/mipmap-anydpi-v26/*.xml`, `mipmap-*/icon.png`, `mipmap-*/launcher_foreground.png` → `…/Resources/…` (all 12 files verified byte-identical with `git hash-object`) |
| 🔀 | `…App.Android/Properties/AndroidManifest.xml` → `SahkoSpot/Platforms/Android/AndroidManifest.xml` |
| ➖ | `Resources/Resource.designer.cs` (generated by the build in MAUI) |
| ➖ | `Properties/AssemblyInfo.cs` (legacy attributes; permissions move to the manifest, F12) |
| ➖ | `Resources/layout/simple_widget_layout.xml`, `Assets/*.ttf` (F9) |
| ➖ | old `MainActivity`'s `Xamarin.Forms.Forms.Init` + `Xamarin.Essentials.Platform.Init/OnRequestPermissionsResult` lines |

Verified, do not add `AndroidResource` items by hand: `Microsoft.Maui.Controls.SingleProject.Before.targets`
line 41 sets `MonoAndroidResourcePrefix` to `Platforms\Android\Resources` (line 40 wires
`Platforms\Android\AndroidManifest.xml`, line 42 the assets prefix), `Microsoft.Maui.Controls.Globs.props`
lines 44–49 then glob `$(MonoAndroidResourcePrefix)/*/*.xml|axml|png|jpg|…`, and the Android SDK pack's
own default globs are switched off (`EnableDefaultAndroidItems=false`, SingleProject.Before line 10).
One directory level of nesting is enough, which is exactly the shape of every migrated file
(`values/styles.xml`, `mipmap-hdpi/icon.png`).

Edits after the move (as actually made):

- **`Resource` alias** (`PriceWidgetProvider.cs`, `NotificationHelper.cs`): the generated designer's
  namespace is pinned in the csproj with `<AndroidResgenNamespace>Sahkonhinta_App.Droid</AndroidResgenNamespace>`,
  because `Xamarin.Android.Common.targets` line 920 of the 35.0.78 pack defaults it to `$(RootNamespace)`
  (here `Sahkonhinta_App`) while the legacy `Resources/Resource.designer.cs` line 13 declared `Resource`
  in `Sahkonhinta_App.Droid` (legacy `RootNamespace`, csproj line 10). Both files therefore say
  `using Resource = global::Sahkonhinta_App.Droid.Resource;` — the same type the legacy ambient lookup found.
- **`MainActivity`**: base class `Xamarin.Forms.Platform.Android.FormsAppCompatActivity` →
  `global::Microsoft.Maui.MauiAppCompatActivity`; delete `Forms.Init` and both `Xamarin.Essentials.Platform`
  calls; keep `[Activity(...)]` verbatim (`Label = "SähköSpot"`, `Icon = "@mipmap/icon"`,
  `Theme = "@style/MainTheme"`, `MainLauncher = true`, the five `ConfigurationChanges`). There is **no
  `LoadApplication` call to replace** — MAUI 9 has no such method (finding F20), the window comes from
  `MauiProgram.CreateMauiApp()` via `MainApplication`. Keep the notification-permission request (code 1001)
  and the two `WidgetUpdateScheduler` calls after `base.OnCreate`; `SetLocale()` runs **before** it (Stage 4).
- **`PriceWidgetProvider`**: keep `[BroadcastReceiver(Label = "SähköSpot", Exported = true, Name = "com.sahkonhinta.widget.PriceWidgetProvider")]`, the `APPWIDGET_UPDATE` filter and `[MetaData("android.appwidget.provider", Resource = "@xml/widget_info")]` **character-for-character** — the installed widget instance is bound to that Java class name, and it is the only component whose Java name must be stable (the crc64 prefix of every *other* generated wrapper changes with the assembly name, which is harmless — finding F21). `SettingsStore.Get(SettingsStore.TaxKey, 1.0)` / `SettingsStore.Get(SettingsStore.ProvisionKey, 0.0)` replace the two `Preferences.Get` lines. Everything else (RemoteViews, bitmap chart, `SahkoHintaWidgetPrefs` cache, `MaxCacheAge`, partial-update hint, refresh PendingIntent with `Immutable`) stays.
- **`WidgetUpdateService`**: `AndroidX.Work` `Worker`/`PeriodicWorkRequest`/`Data` unchanged; the `(OneTimeWorkRequest)builder.Build()` cast and `SetExpedited(OutOfQuotaPolicy.RunAsNonExpeditedWorkRequest)` stay; `BootReceiver`'s `[BroadcastReceiver(Enabled = true, Exported = true)]` + `ACTION_BOOT_COMPLETED`/`ACTION_MY_PACKAGE_REPLACED` filter stay (note: with `targetSdk` raised, `RECEIVE_BOOT_COMPLETED` on Android 15+ still works for this kind of receiver, but confirm the boot path on device, Stage 4).
- **`NotificationHelper`**: unchanged apart from the `Resource` alias.
- **Manifest** (row rewritten 2026-12-04 after re-reading the legacy file line by line — an earlier draft of this row described permissions that file does not contain): delete `package`, `android:versionCode`, `android:versionName`, `<uses-sdk>` (they became MSBuild properties, F5); keep `installLocation="auto"` and the legacy file's **exact four** `uses-permission` lines: `ACCESS_NETWORK_STATE`, `INTERNET`, `RECEIVE_BOOT_COMPLETED`, `POST_NOTIFICATIONS`. There is **no** `WAKE_LOCK`, **no** `FOREGROUND_SERVICE` and **no** `org.apache.http.legacy` `uses-library` in the shipped manifest, so none are added — adding permissions the released build never declared is not parity (F26). `<application>` keeps exactly `android:label="SähköSpot.Android"` + **`android:theme="@style/MainTheme"`** (see the D8 correction below) and nothing else: the icon comes from `[Activity(Icon = "@mipmap/icon")]`, and `allowBackup`/`supportsRtl` are left unset so they keep the platform default they have today (F26). No `android:name` on `<application>`: the legacy project has no `[Application]` class, MAUI's `MainApplication` adds one automatically.
- **`styles.xml` (D8, corrected during Stage 3)**: *not* a verbatim copy. The MAUI aar does ship the Xamarin.Forms compat aliases, but `MainTheme`/`MainTheme.Base` alias to `Maui.MainTheme`, which **keeps a native ActionBar** this app never had. `styles.xml` therefore declares `<style name="MainTheme" parent="Maui.MainTheme.NoActionBar">` with the legacy items inside; `@style/MainTheme` references in the manifest and `[Activity]` stay byte-identical. The aar's `res/values-v35/styles.xml` sets `android:windowOptOutEdgeToEdgeEnforcement` = `?attr/maui_edgetoedge_optout` (true) on `Maui.MainTheme.Base`, so the opt-out is inherited (F14).
- **Theme & splash (D7/D8)**: no splash image exists in the legacy app and none is added — the template's `Resources/Splash` + `Resources/AppIcon` + `Resources/Styles` and the `MauiIcon`/`MauiSplashScreen` items are gone, and the launch screen stays what it is today: `MainTheme`'s `android:windowBackground` = `@color/colorPrimaryDark`. `MainActivity` and the manifest both keep `@style/MainTheme` (the local one, parent `Maui.MainTheme.NoActionBar`); `@style/Maui.SplashTheme` is deliberately not used.

Commit: `stage-3: move the widget, notification and WorkManager layer into the MAUI platform project`.

**USER CHECK:** the widget you already placed on the home screen **survives the install** (same receiver name); it shows the cached price immediately, then refreshes; the refresh button works; the chart bitmap re-renders when you resize the widget; after a device reboot the widget updates within ~15 min; the ongoing notification is present with the price in the status bar; logcat filtered on `SahkoWidget` shows no `ResourceNotFoundException` / `SecurityException` / `ClassNotFoundException: com.sahkonhinta.widget.PriceWidgetProvider`.

### Stage 4 — MainActivity extras (culture, permissions, receiver identity)

- ✏️ **Culture (D2 settled + F19):** set `fi-FI` in `MauiProgram.CreateMauiApp()` on the UI thread (`CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo("fi-FI")`) — that is the earliest point that is still *before* `App`/`MainPage` are constructed, because MAUI builds the app inside `MauiAppCompatActivity.OnCreate`. Keep `MainActivity.SetLocale()` but move it **before** `base.OnCreate(savedInstanceState)`. Do **not** use `DefaultThreadCurrentCulture` and do not put it in `MainApplication`: that would re-culture the WorkManager worker and change the widget's number formatting (F6) — a visible change to a widget the user already has placed.
- ✏️ `MainActivity.cs`: keep the POST_NOTIFICATIONS request (request code 1001, `Build.VERSION.SdkInt >= Tiramisu` guard) as-is; add a comment about why we don't switch to MAUI's `Permissions` API (behaviour parity, and Stage 1's diagnostic page already proves the grant reads correctly through `Permissions.CheckStatusAsync<Permissions.PostNotifications>()`).
- ➖ Nothing else. **Only if** the widget vanished after an upgrade install (i.e. the ACW name changed and the manifest now carries a `crc64…` class), pin it: add `[Register("com.sahkonhinta.widget.PriceWidgetProvider", DoNotGenerateAcw = true)]` on `PriceWidgetProvider`. The old manifest comment says the receiver was already moved off a generated name, so this should be unnecessary — that is the whole point of checking the merged manifest (Part F) before reaching for it.
- ✅ Edge-to-edge needs no handling here: D1 landed on `targetSdk` 35 and MAUI 9 already sets `android:windowOptOutEdgeToEdgeEnforcement` to true on `Maui.MainTheme` (see F5). Re-check it at Stage 5b when the TFM goes to `net10.0-android36.0` — **H11 §2 supersedes the "just a theme item" expectation written in F5.**

Commit: `stage-4: preserve fi-FI UI-thread culture and the notification-permission flow`.

**As executed (2026-12-04):** all three items were already in the tree when Stage 3 was committed — `SetLocale()` runs before `base.OnCreate` and `MauiProgram.CreateMauiApp()` pins `CurrentCulture`/`CurrentUICulture` (no `DefaultThreadCurrentCulture`, nothing in `MainApplication`); the POST_NOTIFICATIONS flow keeps request code 1001 and the `Tiramisu` guard with the "why not MAUI's `Permissions` API" comment; and the `[Register(DoNotGenerateAcw)]` fallback was **not** needed, because `Name = "com.sahkonhinta.widget.PriceWidgetProvider"` is on the class (F21). So the Stage 4 commit is the verification runbook (Part F, rewritten for the paths on this machine, plus the two new probes below) and these notes.

**USER CHECK:** kill the app and reboot the phone; at the next hour boundary the widget, notification and status-bar number update without opening the app; **confirm the widget's decimal separator and the status-bar icon glyph are unchanged from today** (D2 keeps them unchanged; if they changed, the culture leaked process-wide and F19's placement is wrong); confirm the HINNAT list still shows `fi-FI` number/currency formatting on first launch (this is what the `SetLocale` ordering fix protects). Then run the two probes Part F added: the `<float>` element type of `TaxPercentage`/`SpotProvision` in `<pkg>_preferences.xml` (F24), and the `0.37` spot-provision parse probe, which is the only test that can actually see the culture on a Finnish-language phone (`SpotProvision` must come back as `37`, exactly as the released app stores it today).

### Stage 5 — UI parity pass (deferred items land here)

Concrete edits, in this order:

1. **Bottom tab bar (D3 / F4)** — pick one: accept the top bar, or convert `MainPage` to Shell `TabBar`/a custom bottom bar. If converted, `App.xaml.cs` wiring (`MainPage = new MainPage()`) becomes the Shell, and `TabbedPage`-only properties (`BarBackgroundColor`, `SelectedTabColor`, `UnselectedTabColor`) move to Shell's tab theming — the closest MAUI equivalent, but not a like-for-like mapping: verify the tab strip colours.
2. **Font/spacing spot-check — read H13 first, because this is the one place the migration is *expected* to look different.** The legacy project never embedded the six `.ttf` files (they are `None` items in an SDK-style project whose defaults embed only `.resx`), so the shipped app renders the `FontFamily` aliases against the Android default face. The MAUI project does embed them (`<MauiFont Include="Resources\Fonts\**" />` + the six `AddFont` aliases), so SpaceGrotesk/Inter genuinely appear. Decide at the device check: keep the real fonts (recommended — it is what the 2022 "custom fonts" commit intended) or delete the six `AddFont` lines and the `MauiFont` glob to reproduce the Play build exactly. Independently: `CharacterSpacing="2.6"` (line 46) and `CharacterSpacing="-1"` (lines 138, 163, 338) — MAUI interprets the value in em, and that spacing was authored against a font that never loaded, so the header "SähköSpot" may sit differently either way. Compare side by side (F2 second device).
3. **`Frame` → `Border`** and **`ListView` → `CollectionView`** (11 and 2 uses, counted in both trees) — optional, only once the migration itself is accepted. Both are warning-only; the exact attribute-by-attribute mapping, and the two places where a mechanical swap changes how the app looks (card shadow, corner clipping), are in **H14**.
4. Optional: share the tercile palette between UI and widget (F16), and drop the redundant `ContainsKey` guards (F8).

Commit(s): `fix(maui): restore bottom tab bar` / `refactor(maui): replace obsolete Frame and ListView` etc. — **as actually committed, one commit per the ground rules: `stage-5: …` (see H10).**

**As executed (2026-12-04):** item 1 needs no code (H9 + F30). Item 2 is a device check. Items 3 and 4 stay deliberately undone (F31). What Stage 5 *did* change is the two APIs that would have stopped the port compiling at all: `Rectangle` → `Rect` and `new Color(c.R, c.G, c.B, a)` → `c.WithAlpha(a)` (F28), plus the `SettingsStore` comments that repeated the wrong storage type (F29). So Stage 5 is code-fidelity work, and the visual pass (fonts, spacing, colours, tab strip) is still yours on the device.

**USER CHECK:** side-by-side against the still-installed Play build: header spacing, card corners/borders, list row heights, chart bar width/spacing, tab bar position and colours, entry field look.

### Stage 5b — MAUI 10 / API 36 bump (**not started: this machine cannot install the 10 band**)

A release blocker, not an improvement: Google Play's target-API ladder moved to **API 35 from 2025-08-31** and to **API 36 from 2026-08-31**, so an API 35 build can stay installed but can no longer be updated on Play. .NET 9 is out of support as of today. Full findings and the reasoning: **Part H, H11**. Order of operations:

1. Developer installs: the .NET 10 SDK + 10-band `maui`/`android` workloads through the Visual Studio Installer, and `sdkmanager "platforms;android-36" "build-tools;36.0.0"`. Without the platform, the build fails as `XA5207`; without the workloads, `dotnet workload install maui` fails here with `NETDL001`/`NU1303`.
2. Run **`.\stage-5b-bump.ps1`** (repo root; `-DryRun` first). It applies the nine mechanical edits below as exact literal text, refuses to write anything if a pattern is missing or appears an unexpected number of times, and preserves each file's BOM and line endings — it was tested against copies of the three files on 2026-12-04, again on 2026-12-05 (**H21**) and again on 2026-12-19 after the warning cleanup re-shaped the `DisplayAlert` call sites and added the Service pin (9/9 edits proposed, 14/14 assertions). If it refuses, the files have drifted from what the plan describes: read the message, fix the pattern, do not hand-edit around it.
   - `SahkoSpot.csproj`: `<TargetFramework>net10.0-android36.0</TargetFramework>` (and, if VS asks, `<TargetPlatformVersion>36.0</TargetPlatformVersion>`), the `Xamarin.AndroidX.Work.Runtime` line 2.9.0 → 2.12.0 (2.12.0 is `net10.0-android36.0`-only, F10 table; 2.11.2.1 is the alternative that carries both bands), the `Xamarin.AndroidX.Lifecycle.Service` pin 2.8.7.3 → 2.11.0.1 **in lockstep** (Work.Runtime 2.12.0's nuspec floor for Service is 2.11.0.1, verified 2026-12-19 — leaving the old pin past the bump would be a downgrade, `NU1605`; see the 2026-12-19 warning-cleanup bullet in the census), and the toolchain comment, so it stops describing a MAUI 9 TFM.
   - `MainPage.xaml`: `SafeAreaEdges="Container"` on the two `ContentPage`s (H22 has the current line numbers: L131 HINNAT, L335 ASETUKSET), because MAUI 10 makes `ContentPage` edge-to-edge by default and the property does not exist in MAUI 9 (H11 §2).
   - `MainPage.xaml.cs`: the four `DisplayAlert` calls → `DisplayAlertAsync` — since the 2026-12-19 cleanup all four are bare `await DisplayAlert(` calls (two in `FetchJsonDataAsync`, two in `OnEntryUnfocused`), so the script's pattern is that string × 4. `DisplayAlert` becomes `[Obsolete]` at 10.0.130 and `DisplayAlertAsync` does not exist at 9.0.111, so this is another rename that cannot be prepared early (H20).
   Nothing else in the csproj. The H20 deferral is spent: the three `Application.Current.MainPage` reads and the `App.xaml.cs` write were removed on 2026-12-19 (user override of the "parity first, warnings second" deferral — reads became bare/`this.` calls, the write became a `CreateWindow` override), so no `Application.MainPage` surface is left for Stage 5b to touch (H20's override note).
3. Compile, and paste the warning list: expect `CS0618` on the two `ListView`s **only** — they become `[Obsolete]` in MAUI 10 (H11 §4), and every other MAUI `CS0618` is gone: `Frame` became `Border` on 2026-12-10 and the 4 `Application.MainPage` sites were removed on 2026-12-19 (H20 override). The four `DisplayAlert` CS0618s should be *absent* because of the rename — if they appear, the rename did not happen. Keep them all visible — H14 explains why `<NoWarn>CS0618</NoWarn>` is the wrong answer; `CollectionView` is the eventual fix, not a Stage 5b requirement.
4. Re-run Part F steps 1-7 on the same device — `versionCode 2`, the merged theme, the receiver class name, both prefs files and their element types (H11 §5: the `double`-as-string storage is unchanged in 10.0.130, so the continuity guarantee holds).
5. Then the Stage 5b-only UI pass: status-bar legibility over the aurora gradient, the chart's bottom edge, the tab bar clear of the gesture pill, keyboard behaviour on ASETUKSET (H11 §2 also mentions the `WindowSoftInputModeAdjust.Resize` note — this app sets no soft-input mode, so nothing to do unless the keyboard covers the entry), and the widget's `RemoteViews` on Android 16. `ListView`→`CollectionView` and `Frame`→`Border` become worth doing at this point.

Commit: `stage-5b: bump to net10.0-android36.0 (MAUI 10)`.

### Stage 6 — Release build

- ⚠️ Know what the defaults are before deciding (H17, measured from the installed SDK): a plain `Release` build **already** trims (`PublishTrimmed=true`, `AndroidLinkMode=SdkOnly`, `TrimMode=partial`, warnings suppressed) **and** AOT-compiles (`RunAOTCompilation=true`, profiled), and emits an `.aab` plus an extra `.apk`. That is fine to ship, but it changes two runtime variables at once — and this app's risky surface is `dynamic` + `JsonConvert` (F14).
- So run Release in two steps: **(a)** parity run with `-p:PublishTrimmed=false -p:RunAOTCompilation=false` to confirm the UI, widget, notification and settings behaviour with no linker/AOT variable in play; **(b)** shipping run with the SDK defaults, then re-check the widget end-to-end (it is the code path that does the reflection) and read the merged manifest on the extra `.apk`, not the `.aab`. Note that a Release APK is not debuggable, so `part-f-checks.ps1` probes 2/3 cannot read its `shared_prefs` — the prefs diff has to come from the Debug build that was installed just before it, which is the upgrade install being tested anyway. Keep both switches out of the csproj.
- **How to set them without a command line:** every one of those defaults is written as `Condition="'$(X)' == ''"` (DefaultProperties.targets L64-100), so anything defined earlier wins — including a temporary `SahkoSpot\Directory.Build.props` (verified: none exists in the repo or in any parent directory, so nothing conflicts):

  ```xml
  <Project>
    <PropertyGroup Condition="'$(Configuration)' == 'Release'">
      <PublishTrimmed>false</PublishTrimmed>
      <RunAOTCompilation>false</RunAOTCompilation>
    </PropertyGroup>
  </Project>
  ```

  Build `Release` in VS with that file present, then delete it — it must not be committed, because committing it would silently change what "Release" means for the next person. Side benefit worth knowing: with `PublishTrimmed=false`, L82-83 leave `AndroidLinkMode=None`, so step (a) really is "Debug runtime semantics, Release packaging" (`EmbedAssembliesIntoApk=true`, no fast deployment, unsigned-by-default). Step (b) is just deleting the file.
- Test an upgrade install (not a clean install) of the **Release** build over the Debug build you have been using, so `versionCode 2` and the signing key line up — and read H16 §1 first: the signing decision is the one step that can wipe `SharedPreferences`, and no `debug.keystore` exists on this machine yet (H17 §3).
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

Paths as they actually are on this machine (MAUI 9 TFM, build-tools 35.0.0, `adb` from the SDK's `platform-tools`):

Probes 1-3, the worker class-name check (H18) and the merged-manifest dump are also packaged as **`part-f-checks.ps1`** in the repo root: run it from the repo root with the phone attached and it prints the same report (it locates `adb`/`aapt` itself and picks the newest APK under `SahkoSpot\bin`). It is read-only unless you pass `-Trigger` (which sends the `APPWIDGET_UPDATE` broadcast). Probes 2/3 read the app's private files with `run-as`, which only works on a **debuggable** build, so do the settings/widget-cache reads while a Debug build is installed; on a Release APK the script says so instead of printing noise. For the Stage 5b settings test it does the before/after work for you: `-Snapshot` before installing the MAUI 10 build, `-CompareSnapshot` after - the diff ignores only `widget_updated`, so a lost `TaxPercentage` is impossible to miss. It also runs a device-free probe **S** first, which greps `SahkoSpot\MainPage.xaml` for the five H22 spacing pins, and it now skips probes 1-6 with a clear message when no device is attached (without that guard `adb logcat` waits for a device forever, which makes the script look hung). It also starts the `adb` daemon detached (`adb start-server` via `Start-Process -WindowStyle Hidden`, with neither `-Wait` nor `-RedirectStandardOutput`): a daemon cold-started by a redirected/piped `adb` call inherits that handle and never closes it, so the script prints its whole report and the calling process still sits there hours later (killing `adb.exe` releases it). Measured after the fix: 3.9 s for the whole no-device run on a cold daemon. The commands below stay authoritative; the script is only a convenience wrapper over them.

```powershell
$sdk = "C:\Program Files (x86)\Android\android-sdk"
$adb  = "$sdk\platform-tools\adb.exe"
$aapt = "$sdk\build-tools\35.0.0\aapt.exe"
$pkg  = "com.companyname.s_hk_hinta_app"
$apk  = Get-ChildItem "SahkoSpot\bin\Debug\net9.0-android35.0\*-Signed.apk" | Select-Object -First 1

# 1. what is installed right now: package, versionCode, targetSdk, signing
& $adb shell dumpsys package $pkg | Select-String "versionCode|versionName|targetSdk|minSdk"

# 2. the settings container (F1): the file must be <pkg>_preferences.xml with TaxPercentage/SpotProvision
& $adb shell run-as $pkg ls shared_prefs
& $adb shell run-as $pkg cat "shared_prefs/${pkg}_preferences.xml"
#    Record the XML *element name* of the two keys, not just the value. Both Xamarin.Essentials 1.7.0
#    and MAUI 9.0.111 store a double as a STRING written with InvariantCulture
#    (editor.PutString(key, Convert.ToString(value, CultureInfo.InvariantCulture)), read back with
#    GetString + double.TryParse(..., InvariantCulture)) - neither uses PutFloat for a double.
#    So the expected shape is a string element whose *text* is the number:
#        <string name="TaxPercentage">1.23</string>
#    A float element (written as <float name="..." value="..." />) would be the failure mode: MAUI's
#    GetString would then throw ClassCastException on first read, and SettingsStore would need a
#    float-tolerant read. Corrected 2026-12-04 - an earlier note here claimed <float>, from a wrong
#    reading of the two implementations (superseded by F29).
#    and the widget's own cache container, which must survive the upgrade untouched:
& $adb shell run-as $pkg cat shared_prefs/SahkoHintaWidgetPrefs.xml

# 3. the MERGED manifest of the APK you built: application theme, receiver class, permissions
& $aapt dump xmltree $apk.FullName --file AndroidManifest.xml
#    expect: package=$pkg versionCode=2 versionName=1.1 minSdk=31 targetSdk=35
#            application android:theme=@style/MainTheme
#            receiver com.sahkonhinta.widget.PriceWidgetProvider (exported) with
#            META_DATA android.appwidget.provider -> @res/xml/widget_info.xml

# 4. widget identity and the update path
& $adb shell pm list packages | Select-String sahkonhinta
& $adb shell am broadcast -a android.appwidget.action.APPWIDGET_UPDATE -n "$pkg/com.sahkonhinta.widget.PriceWidgetProvider"

# 5. WorkManager state after an upgrade install (F21): the periodic job must still be scheduled
& $adb shell dumpsys jobscheduler | Select-String $pkg

# 6. widget / worker / notification / crash logs
& $adb logcat -s SahkoWidget SahkoHinta WorkManager MONO AndroidRuntime

# 7. the fi-FI culture probe (F19) - the only check that can actually see the culture, because the
#    phone's own locale is fi-FI so every decimal comma looks right either way.
#    In ASETUKSET type 0.37 into the spot-provision field and tab out, then read the stored value:
& $adb shell run-as $pkg cat "shared_prefs/${pkg}_preferences.xml"
#    SpotProvision = 37    -> fi-FI is active (dot = thousands separator): legacy behaviour, correct
#    SpotProvision = 0.37  -> the culture was NOT set before the page parsed it: F19 fix broken
#
# 8. fonts (H13). The legacy app never embedded its six .ttf files, so the Play build shows the
#    Android default face where the XAML asks for SpaceGrotesk/Inter; this build does embed them.
#    A different-looking header/price typography is therefore expected, not a regression.
#    A mistyped file name/alias shows up as MAUI's own log line, so check for it while the app starts:
& $adb logcat -c
& $adb logcat | Select-String -Pattern "Unable to load font"
```

The culture probe looks like a bug because it is one, faithfully carried over: `OnEntryUnfocused` parses with the thread culture but then validates with `Regex.IsMatch(text, @"[0-9]+(\.[0-9]*)?$")`, so a comma input always raises the "Anna numeroarvot kahden desimaalin tarkkuudella" alert and a dot input is stored with the dot read as a thousands separator. That is what the released app does today, and it is the reason `SetLocale()` has to run before the page exists: with the wrong culture the *stored number* changes (37 vs 0.37), which is a settings-corrupting difference rather than a cosmetic one. Do not fix it during the migration — it belongs in a separate post-migration change (Stage 5 note).

The plan's device checklist stays valid; add these five: merged manifest shows the **unchanged** receiver name `com.sahkonhinta.widget.PriceWidgetProvider`; `shared_prefs` filename unchanged before/after Stage 2; no new `SecurityException` from the raised `targetSdk`; the settings snapshot equals the recorded values after every stage; and the price-list rows / average pair / price-list header / spot-provision row keep the legacy **6pt** gaps (H22 — `Grid.ColumnSpacing` and `StackLayout.Spacing` default to 0 in MAUI but 6 in Xamarin.Forms, so they are now pinned explicitly at `MainPage.xaml` L174, L281, L291, L313 and L374).

**What the Visual Studio build is expected to say** (so a warning list is not mistaken for a regression). From the migrated tree, at MAUI 9 / `net9.0-android35.0`, the full expected set is:

- `CS0618` × 11 — the 11 `<Frame …>` elements in `MainPage.xaml`: L150, L172, L202, L224, L269, L280, L290, L312, L345, L367, L373. (A 12th `<Frame` match, L151, is the `<Frame.Background>` property element, and there is one `Style TargetType="Frame"` at L89.) `Frame` is already `[Obsolete]` in MAUI 9 ("Frame is obsolete as of .NET 9. Please use Border instead", H14). Whether the `Style TargetType="Frame"` at L89 and the `<Frame.…>` property element add warnings of their own is **not** verified — XAML-generated code does not always surface obsolescence warnings — so treat 11 as the floor, not the exact number. Both XAML trees have identical counts (11 `Frame` elements + 1 `Frame` style + 2 `ListView` elements in the legacy file and in the MAUI one), so the migrated page is a faithful copy.
- `CS0618` × 4 — `Application.MainPage`: the write in `App.xaml.cs` L18 and the three reads in `MainPage.xaml.cs` L355, L362 and L416 (the chart-width fallback). Both accessor halves are `[Obsolete]` already at 9.0.111 (H20).
- No nullability warnings at all — `<Nullable>disable</Nullable>` (`SahkoSpot.csproj` L29), so `Application.Current` being nullable produces no `CS8602` (H20).
- Nothing from `Platforms\Android\` beyond what the legacy code always produced (`WidgetUpdateService.cs` is byte-identical to the legacy file, and the other three differ only in comments, the `Resource` alias, the two `SettingsStore` reads, and — added 2026-12-07 after the first full VS build hit CS0104 there — the `Color`/`Paint`/`Rect` using-aliases below).
- `CS0104` in the two `Platforms\Android` files — **was** real, fixed 2026-12-07. MAUI's implicit global usings (`Microsoft.Maui.Controls.Globs.props`, on because of `<ImplicitUsings>`) import `Microsoft.Maui.Graphics`, which publicly defines `Color`, `Paint`, `Rect`, `Point`, `PointF`, `Size`, `PathF`, `BlendMode` (metadata-verified in the 9.0.111 `net9.0-android35.0` assembly) — the same names `Android.Graphics` defines, and in those files both are in scope at the compilation-unit level, so every unqualified use is ambiguous. Xamarin.Forms added no global using, which is why the identical legacy code compiled clean. Fix: `using Color = Android.Graphics.Color;` and friends — a using alias outranks namespace imports at the same level, so the unqualified names keep their legacy meaning and not one line below the usings changes. `MainPage.xaml.cs` uses the **Maui** `Color` on purpose and imports no `Android.Graphics`, so it must stay un-aliased.
- `NU1608` × 1 in `SahkoSpot.csproj` — **left in on purpose**. `Xamarin.AndroidX.Work.Runtime 2.9.0` (the csproj's only direct AndroidX reference) pulls in `Lifecycle.Service`/`Lifecycle.LiveData` 2.6.2.3, whose nuspecs bound `Lifecycle.Runtime` with the hard range `[2.6.2.3, 2.6.3)` (nuspec-verified); when the rest of the restore graph resolves Runtime higher (seen: 2.8.7.3), NuGet keeps the higher version and warns. The higher resolver could not be pinned down from this checkout — `Microsoft.Maui.Controls` 9.0.111 carries no AndroidX dependencies (nuspec-verified) and nothing in the local package cache asks for Runtime 2.7/2.8 — so the safe reading is a binding-packaging artifact (the ranges come from the Java POMs the bindings were generated from; the AARs are binary-compatible), not a runtime problem. Pinning Runtime back down is refused because the unknown higher-version requester could then hit a runtime `MissingMethodException`; `NoWarn` is refused because it would hide the next real conflict. The warning stays visible as the price of that.
- `CS1570` × 5 in `Services\SettingsStore.cs` — real, fixed 2026-12-07: two doc comments carried bare angle brackets the XML parser read as tags (`"<package>_preferences"` and `<hard-coded default>`); escaped / reworded. And the `Frame` `CS0618`s surfaced as × 3 in the source-generated `obj\...\MainPage.xaml.sg.cs` (L57/87/93), not the × 11 of the census above — the XAML compiler does not surface one warning per element, so the floor is optimistic in that direction too. The rule is unchanged: keep them visible (H14), convert to `Border` only after the on-device parity check.
- 2026-12-08 rebuild (after pulling `4f88d9e`): the CS0104 and the CS1570s are gone; the only remaining errors are `CS0103` × 7 — `AbsoluteLayoutFlags` at the seven `SetLayoutFlags` sites in `MainPage.xaml.cs` (L504/520/541/596/611/625/639). Root cause: MAUI 9 defines `AbsoluteLayoutFlags` in **`Microsoft.Maui.Layouts`** (metadata-verified public in `Microsoft.Maui.dll`, same members as the XF enum: None/XProportional/YProportional/WidthProportional/HeightProportional/PositionProportional/SizeProportional/All), and that namespace is **not** in the Globs.props implicit-global-using list (verified against the 9.0.111 props) — XF had it in `Xamarin.Forms`, which Stage 2 removed. Latent since Stage 2 (the file has not changed since), not a regression from the alias fix — usings are file-scoped. Fix: explicit `using Microsoft.Maui.Layouts;` in `MainPage.xaml.cs`; the namespace's other 17 public types (the Flex*/StackLayoutManager family) collide with no name used anywhere in the project, so the using cannot add ambiguity.
- 2026-12-19 full-solution build (after `c0e2cf1` — the Frame→Border conversion and the price/tax decimal pins): the `Frame` `CS0618`s the census above expected are **gone** — the 2026-12-10 Border conversion removed them. The MAUI project's only `CS0618`s are now the 4 `Application.MainPage` sites, whose line numbers shifted with the conversion: the reads are `MainPage.xaml.cs` L366, L373 and L427 (the L355/L362/L416 in the bullets above and in H20 are pre-conversion). The build also showed three items this census had not recorded; all are now part of the expected set: **(1)** the XamlC hint "Binding could be compiled to improve runtime performance if x:DataType is specified" × 6 — one per `{Binding}` in the two ListView row templates (`MainPage.xaml` L319, L321 ×2, L347, L349 ×2). The row items are anonymous types (`MainPage.xaml.cs` L176-185, `new { date, value, color }`), so there is no named type for `x:DataType` to point at; fixing it means introducing a row class — perf-only, deferred with the Stage 5b tidy-ups, warning stays visible. **(2)** `CS4014` × 2 on a full rebuild (× 1 on an incremental build where the shared project is up to date) — `reloadButton_Clicked` (`MainPage.xaml.cs` L303) fires `FetchJsonDataAsync(forceRefresh: true)` without awaiting; intentional fire-and-forget (the reload button must not block the UI; the method has its own try/catch). The second copy is the identical line in the shared netstandard2.0 project (legacy `MainPage.xaml.cs` L280), which compiles into the same solution build; the legacy build always emitted it, so this is carried-over behaviour, not a porting slip. **(3)** the `Color.FromHex` × 7 — **fixed 2026-12-19**: the 7 chart-colour sites in `MainPage.xaml.cs` (L457-460, L673-676) renamed to `Color.FromArgb`, the very method `FromHex` delegates to (Stage-1 note above); zero behavior diff, and the post-rename rebuild confirmed all 7 gone. **(4)** `CA1416` × 2 — `MainActivity.cs` L105/L107 reference `Android.Manifest.Permission.PostNotifications` (an API 33+ symbol) from a call site the analyzer considers reachable at minSdk 31: a **false positive** — `RequestNotificationPermission()` early-returns below `BuildVersionCodes.Tiramisu` (API 33, L102-103), a guard form CA1416 does not track. The identical code sits in the legacy `MainActivity.cs` L63/L65 and Stage 4 keeps it verbatim for notification-permission parity (D2/F6); the old-format legacy csproj never ran the .NET SDK's CA analyzers, which is why the warning is new to the MAUI build. Keep it visible like the rest — do not restructure the guard during the parity check. Two reading notes: the `NU1608` Lifecycle.Service line can appear twice in one VS paste (once with the `NU1608:` prefix) — it is still the single × 1 of the bullet above; and a **full-solution** build additionally shows the frozen legacy warnings — `MSB3277` (Microsoft.CSharp 2.0.5.0 vs 4.0.0.0: the MonoAndroid v1.0 targeting-pack facade vs the netstandard2.0 shared-project DLL) and `NU1608` × 2 (Xamarin.Forms 5.0.0.2515 vs the deliberate AndroidX pins in `Sahkonhinta App.Android.csproj` L66-67). Those pre-date the migration and are frozen by ground rules 5-6 until Stage 7; building `SahkoSpot` alone hides them. *(Superseded later the same day: the user approved minimal legacy edits — the next bullet's item (f) fixes all four.)*
- 2026-12-19 warning cleanup (user instruction "I want all of these gone" — it overrides the Stage 5b deferrals for the MAUI project): every warning the full-solution build showed from `SahkoSpot` is fixed in one pass; the four legacy-tree lines (the shared-project `CS4014` copy, `MSB3277`, the two legacy `NU1608`s) stay frozen under ground rules 5-6. **(a)** `CS0618` × 4 `Application.MainPage` — the `App.xaml.cs` write became a `CreateWindow` override (`=> new Window(new MainPage())`, the same wiring the base `CreateWindow` performs internally; no `?` on the parameter because `<Nullable>disable</Nullable>` would make the annotation itself warn, CS8632), and the three reads became plain calls: the two `OnEntryUnfocused` alerts are bare `DisplayAlert`, and the chart-width fallback is `this.Width` (`Width` is a non-nullable `double`, so the old `?.`/`?? 360` was dead code — same value, same clamping below). **Part F watch item:** window creation now happens in `CreateWindow` instead of the `App` ctor — exactly the ordering change H20 flagged — so the launch-parity check (first frame, theme, locale, the two alert paths, the chart width) is now load-bearing for this change, not just for the port. **(b)** XamlC binding hint × 6 — new `SahkoSpot\PriceRow.cs` (properties `date`/`value`/`color`, named to match the `{Binding}` paths exactly; compiled bindings resolve against the type, so the names must not drift), `x:DataType="local:PriceRow"` on both `DataTemplate`s plus the `xmlns:local` on the root, and both anonymous-type projections now project to `PriceRow`. The `dynamic` fields and `DrawChart`'s `(double)p.value` are unchanged — same members, same names. **(c)** `CS4014` (MAUI copy) — `reloadButton_Clicked` is `async void` + `await FetchJsonDataAsync(forceRefresh: true)`; safe because `FetchJsonDataAsync` has its own `try/catch`, so no exception can escape to the sync context, and the button still never blocks the UI thread. The legacy shared-project copy keeps its `CS4014` (frozen) — until item (f) lands the same day. **(d)** `CA1416` × 2 — the `Build.VERSION.SdkInt < Tiramisu` early-return was rewritten as `OperatingSystem.IsAndroidVersionAtLeast(33)` gating the same two lines: the analyzer only tracks `OperatingSystem`/`RuntimeInformation` guards (CA1416 docs), which is why the old form was flagged; same condition, same API 33+ behaviour, no `#pragma`, no `NoWarn`. This supersedes the previous bullet's "do not restructure the guard during the parity check" — the restructure is behaviour-identical, but the notification-permission probe should still confirm the request fires on an API 33+ device. **(e)** `NU1608` — **fixed, not left in.** The census bullet above refused to pin `Lifecycle.Runtime` *down*; the correct direction is up: `obj/project.assets.json` + the cached nuspecs show the whole lifecycle train already resolves to 2.8.7.3 (MAUI 9's own graph: AppCompat 1.7.0.6, Fragment, Activity, Navigation), and the only laggard is `Lifecycle.Service` 2.6.2.3 — dragged in at `Work.Runtime` 2.9.0's declared minimum, whose nuspec bounds Runtime `[2.6.2.3, 2.6.3)`. The csproj now pins `Xamarin.AndroidX.Lifecycle.Service` **2.8.7.3** (the alignment-bump release, xamarin/AndroidX tag `20250425-alignment-bumps-20250430`): it requires Runtime `[2.8.7.3, 2.8.8)` — exactly what the graph has — and Kotlin.StdLib 2.0.21.3, also already resolved; `Work.Runtime`'s Service floor is open, so nothing else moves and the WorkManager Java library stays at 2.9.0. **Stage 5b lockstep:** `Work.Runtime` 2.12.0's nuspec floor for Service is 2.11.0.1 (verified 2026-12-19), so `stage-5b-bump.ps1` now moves the pin to 2.11.0.1 in the same run it bumps Work.Runtime — leaving 2.8.7.3 past the bump would be a downgrade (`NU1605`). **(f)** The four legacy lines — **fixed the same day, under an explicit user exception to ground rules 5-6** (scope: warning-level edits only; no pin bumped, removed or added; the legacy tree stays buildable). **(i)** shared-project `CS4014`: legacy `MainPage.xaml.cs` `reloadButton_Clicked` is now `async void` + `await FetchJsonDataAsync(forceRefresh: true)` — the same shape as the MAUI fix in (c), safe for the same reason (`FetchJsonDataAsync` has its own `try/catch`, and the file already carries two `async void` handlers). **(ii)** `MSB3277` and **(iii)** the two `NU1608`s: a new `PropertyGroup` in `Sahkonhinta App.Android.csproj` (inserted after the first property group, so the package-reference block shifted down 17 lines — the XF pin is now L81, the AndroidX pins L83-87) carries `<NoWarn>NU1608</NoWarn>` plus `<MSBuildWarningsAsMessages>MSB3277</MSBuildWarningsAsMessages>`, with a comment recording the exact constraints: XF 5.0.0.2515's MonoAndroid v13.0 graph bounds `Lifecycle.LiveData` `[2.3.1.1, 2.4.0)` and `Core` `[1.6.0.1, 1.7.0.2]` against the deliberate 2.6.2.3 / 1.12.0.3 pins — the conflict is intrinsic to the pins, so it cannot be resolved without moving them, which rule 6 forbids. `NoWarn` does not cover `MSB####` codes, hence the second property; `MSBuildWarningsAsMessages` is engine-level (`Microsoft.Build`) and format-agnostic, and Microsoft documents it as the tool-warning lever (with the caveat that some MSBuild warnings cannot be demoted — the MSB3277 resolve-assembly conflict is the canonical suppressible case). The `NoWarn` lever was verified for VS's **in-process** legacy restore before being written: `NuGet.SolutionRestoreManager.dll` (VS 17.14) carries the per-project property list `…RestorePackagesPath.WarningsAsErrors.NoWarn.WarningsNotAsErrors.TreatWarningsAsErrors.RestoreSources…` that its restore-spec construction reads off each project, and `NuGet.Commands.dll` — the engine both the MSBuild-task and the in-process paths share — recognises `NoWarn` the same way. (The `NoWarn` hits in `NuGet.PackageManagement(.VisualStudio).dll` / `NuGet.Build.Tasks.dll` are the separate `PackageReference` *item*-attribute path — NuGet/Home#6340 — not the one used here.) After (a)-(f) the **whole solution is expected to build with zero warnings**: the MAUI set has been empty since (a)-(e), and the legacy lines are gone with (f). If the rebuild still shows any of the four, suspect the `NoWarn` plumbing in VS's restore path first — do **not** touch the pins.

Expected *not* to appear: `XA4211`/`F5` (identity lives in the csproj, H5), `XA5207` (the TFM matches the installed platform, H15), any `Resource.Styles`/`Resource.Layout` error (the Stage 3 theme merge, H7), `CS0618` for `ListView` or `DisplayAlert` (those become obsolete only in MAUI 10 — H11 §4, H20), and any `Unable to load font` line at runtime (H13). Stage 5b adds `CS0618` × 2 for the `ListView`s and turns the four `DisplayAlert` calls into `CS0618` unless they are renamed (Stage 5b step 2).

Please paste the full warning/error list anyway — several of the Stage 3–5 edits (`styles.xml` merge, the `AndroidResource` glob, `XamlCompilation`) are only truly proven by a compile.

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

Recommended new row in the plan: **Stage 5b — MAUI 10 / API 36 bump** (TFM line + workloads + platforms, then re-run the Stage 1 and Stage 3 device checks, and look at edge-to-edge on Android 16 for the widget's `RemoteViews`). **As of H11 this row is known to be understated: the bump also changes the framework's window/safe-area handling and turns `ListView` into an obsolete API. Follow H11's order of operations, not this sentence.**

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
| **D8** | **Settled during Stage 1 (see F20)** — Stage 3's activity theme: keep the legacy `@style/MainTheme` **name and both references** (manifest `<application android:theme>` and `[Activity(Theme=…)]`) byte-identical, and change **one attribute** in the moved `styles.xml`: `<style name="MainTheme" parent="Maui.MainTheme.NoActionBar">`. Reason: the aar aliases `MainTheme`/`MainTheme.Base` → `Maui.MainTheme`, **which keeps an action bar**, while the shipping app has none — `Screenshot_20230109-145613.jpg` shows page content starting directly under the status bar and `HINNAT \| ASETUKSET` at the bottom — so inheriting that alias would add a second top bar. Parenting `Maui.MainTheme.NoActionBar` keeps every legacy `<item>` in the file (windowBackground / colorPrimary / colorPrimaryDark / colorAccent / navigationBarColor), adds `windowActionBar=false` + `windowNoTitle=true` + the actionMode items, and still reaches `Maui.MainTheme` in `values-v35`, which is where `android:windowOptOutEdgeToEdgeEnforcement` (= `?attr/maui_edgetoedge_optout`, true) is inherited from — that is what keeps today's insets working under `targetSdk` 35. No `Maui.SplashTheme` (D7: no splash asset), and no extra style: `PlatformMauiAppCompatActivity` re-themes only when it sees `maui_splash=true`, so the declared theme is used as-is. USER CHECK on device: exactly one top bar, no letterboxing, status/nav bar in `colorPrimaryDark`, and `aapt dump xmltree … AndroidManifest.xml` still shows `application android:theme=@style/MainTheme`. |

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

### H7 Stages 2 and 3 as actually executed (deviations from the tables above)

Both stages ran as **copies, not `git mv`** (D12), because the legacy projects must stay buildable until Stage 7.

**Stage 2 — `5544e72 stage-2: port shared UI, services and fonts to MAUI (App, MainPage, SettingsStore, fi-FI locale)`**

- `App.xaml(.cs)`, `Services/PriceDataService.cs`, `Services/SettingsStore.cs`, `Price.cs`, `DateExtension.cs` and the six `.ttf` files were copied in byte-identical (verified with `git hash-object`). `Platforms/Android/MainActivity.cs` lost only its `LoadApplication(new App())` line, with a comment saying why (F20).
- The **`MainPage` UI port was deliberately deferred** to Stage 3: the Stage 1 diagnostic page is what answers F1/F5/F8, and the Aurora UI needs the Stage 3 theme + `styles.xml` + font aliases to render correctly. Consequence: the Stage 2 USER CHECK (tabs, fonts, chart, settings round-trip) cannot pass yet — do it after Stage 3.
- `AppShell.xaml(.cs)` deleted: MAUI's `TabbedPage` throws while Shell is active.
- `SettingsStore` is where F1/F8 converge. The plan's sketch (static `Preferences.Get/Set/ContainsKey`) is correct for MAUI 9 — `Microsoft.Maui.Storage.PreferenceManager`'s XML doc says "Replacement for Xamarin Essentials Preferences" — and as executed it additionally:
  - uses **MAUI's static `Microsoft.Maui.Storage.Preferences`** (`ContainsKey`/`Get`/`Set`, plus the `sharedName` overload for the legacy named container). An earlier note in this bullet claimed it "reads `GetFloat` first, then `GetDouble`, and writes `PutFloat`" — that is **wrong and was never the code** (checked against `git show 5544e72:SahkoSpot/Services/SettingsStore.cs`). What both implementations actually do is store a `double` as an **InvariantCulture string**; see the correction in F24.
  - **dropped the planned `SettingsStore(Context)` overloads.** The widget's `SahkoHintaWidgetPrefs` container holds different keys and a *string* timestamp; routing it through `Preferences` would change which file is used and lose the user's cached widget data. The widget keeps its own `ISharedPreferences` code.
- `<Nullable>disable</Nullable>` added to the csproj: the legacy sources predate nullable annotations and produce ~80 warnings in MAUI, which would bury the obsolescence warnings that matter.
- `<MauiFont Include="Resources\Fonts\*.ttf" />` added, and `MauiProgram.ConfigureFonts` reproduces the six `ExportFont` aliases exactly (including *Medium* → plain `SpaceGrotesk`).

**Stage 3 — `stage-3: port the native Android layer (activity, app widget, WorkManager, resources, theme)`**

- Also carries the **Aurora UI port**, which actually landed in the Stage 2 commit: `MainPage.xaml` (391 lines at Stage 2, 394 after the H22 spacing pins) and `MainPage.xaml.cs` (666 lines). No-compile verification instead of a build: every `{x:Static …}` maps to a real MAUI 9 public static (`Xamarin.Essentials.DeviceDisplay.MainDisplayInfo` → `Microsoft.Maui.Devices.DeviceDisplay.MainDisplayInfo`, `Microsoft.Maui.Controls.Application.Current`, `…Application.Current.MainPage` → `Microsoft.Maui.Controls.Page`); all `{x:Static}` targets, all 16 `{StaticResource}` keys and all `x:Name` fields were checked against the file itself.
- **Corrected the earlier note about `Resources/Styles/{Colors,Styles}.xaml`: they are deleted, and that is deliberate.** The shipped page does *not* use the template's `AppThemeColor`/implicit-style dictionary: it declares its own 18-key Aurora palette + styles inside `<TabbedPage.Resources>` (`MainPage.xaml` lines 12-129) and references only those. `App.xaml` therefore has an empty `<Application.Resources>` and there is no `<ResourceDictionary Source="…"/>` to keep in sync. Verified by extracting the file's own `x:Key` list (18) and its `{StaticResource}` list (16) and diffing them: no key is referenced that the page does not define, and the template's two dictionaries define keys the page never uses. If a shared dictionary is ever wanted, those 18 keys move to `Resources/Styles/Colors.xaml` and `App.xaml` merges them — nothing else has to change.
- `Frame` (11 uses) and `ListView` (2 uses) were **kept**, not converted: both are warning-only in MAUI 9, and converting them is Stage 5's optional item 3.
- **F21 (new) — Java wrapper names change, and only one of them matters.** .NET for Android generates `crc64<hash>.<Class>` for `[Application]`/`[Activity]`/`[BroadcastReceiver]` types with no explicit `Name=`, hashing the **assembly name** (`SahkoSpot`, not `Sahkonhinta_App.Android`). Harmless for `MainActivity`/`MainApplication`/`BootReceiver`, because the manifest in the same APK is regenerated with the new names. Not harmless for the widget: `AppWidgetManager` stores the provider component in the placed-widget record, which is why `PriceWidgetProvider` keeps `Name="com.sahkonhinta.widget.PriceWidgetProvider"` character-for-character.
- **F22 (new) — `AndroidResgenNamespace` defaults to `$(RootNamespace)`** (`Xamarin.Android.Common.targets` line 920, 35.0.78 pack), so the generated designer would declare `Resource` in `Sahkonhinta_App` while the legacy designer declared it in `Sahkonhinta_App.Droid`. As executed the csproj **pins** `Sahkonhinta_App.Droid`, which keeps the legacy code's bare `Resource.` lookups and both `using Resource = …` aliases working unchanged. (D6's suggestion of `Sahkonhinta_App` works too but needs the aliases rewritten.)
- The **theme chain** (F20/D8) is as prescribed: `Platforms/Android/Resources/values/styles.xml` keeps the style *name* `MainTheme` and changes only the parent to `Maui.MainTheme.NoActionBar`, and `MainActivity` still says `Theme = "@style/MainTheme"`. The aar's own `MainTheme` alias is overridden by the app's file of the same name, which is what resource merging is for.

### H8 Stage 3 (native layer) + Stage 4 build-mechanism findings, 2026-12-04

All of this was verified by reading the installed SDK/MSBuild files and the shipped assemblies — **no build was run** (ground rule 1), so it is static evidence, not build output.

**What Stage 3 actually moved** (copies, hashes compared with `git hash-object`): `Platforms/Android/{MainActivity.cs, MainApplication.cs, PriceWidgetProvider.cs, WidgetUpdateService.cs, NotificationHelper.cs, AndroidManifest.xml}` plus `Platforms/Android/Resources/` = `drawable/` ×5, `layout/widget_layout.xml`, `xml/widget_info.xml`, `values/{styles,strings,colors}.xml`, five `mipmap-*/icon.png` + `launcher_foreground.png` pairs, and `mipmap-anydpi-v26/{icon,icon_round}.xml`. Not copied (F9): `layout/simple_widget_layout.xml`, `Resources/AboutResources.txt`, `Resources/Resource.designer.cs` (regenerated), `Assets/*.ttf`, `Assets/presplash.png`. The legacy `values/colors.xml` is **not** copied verbatim — `launcher_background` + the three MAUI theme keys live in the one `values/colors.xml` the MAUI project can have.

**F23 — native resources need no `<AndroidResource>` item, but the SDK glob is only one folder deep.** `Microsoft.Maui.Controls.SingleProject.Before.targets` (L10, L39–42) sets `EnableDefaultAndroidItems=false`, `MonoAndroidResourcePrefix=Platforms\Android\Resources` and picks up `Platforms\Android\AndroidManifest.xml` automatically; `Microsoft.Maui.Controls.Globs.props` (L44–55) then includes `$(MonoAndroidResourcePrefix)/*/*.xml|*.axml|*.png|*.jpg|*.gif`, `font/*.t[tf]c`, `raw/*`. Every migrated file sits at exactly that depth, so an added `**` glob would only duplicate items. Anything two folders deep, or a file type outside that list, still needs an explicit item.

**F24 — MAUI's Android `Preferences` uses the same container as Xamarin.Essentials 1.7 — but the *stored type* claim below was wrong and is corrected by F29.** String-probing the shipped `Microsoft.Maui.Essentials.dll` (9.0.111, `lib/net9.0-android35.0`) shows `GetDefaultSharedPreferences`, `GetSharedPreferences`, `PutFloat`/`GetFloat`/`PutInt`/`PutLong`/`PutString` and no `xamarinessentials` string anywhere. Consequences: (a) MAUI's default container is the AndroidX default file `<package>_preferences.xml`, i.e. the legacy app's settings file — confirmed; (b) a MAUI *named* container is literally `GetSharedPreferences(name)` → `<name>.xml`, so asking for the container name `com.companyname.s_hk_hinta_app.xamarinessentials` reads exactly the file Essentials 1.7 used — that is what `SettingsStore.LegacyContainer` does, and MAUI will never read it by itself; (c) ~~a MAUI `double` goes in through `PutFloat`~~ **no: both write it with `PutString` — see F29.** The probe cannot distinguish the two, because every native setter/getter name is present in the assembly regardless of which one the `double` overload calls.

**F25 — the port subclasses `MauiAppCompatActivity`, not the template's `MauiActivity`.** `Microsoft.Maui.MauiAppCompatActivity` (9.0.111, `src/Core/src/Platform/Android/`) is the direct equivalent of `FormsAppCompatActivity`: it does the host init `Forms.Init` used to do, and it does *not* add a splash-window step. Keeping it means the legacy `[Activity(...)]` attribute (label, `@mipmap/icon`, `@style/MainTheme`, `ConfigurationChanges`) and the permission/locale code stay byte-identical. Two related checks: `LoadApplication` does not exist anywhere in `Microsoft.Maui.dll` 9.0.111 (string-probed), and neither that class nor `MauiApplication` exposes a static `Instance` — which is fine, because no code in either tree ever used one (`grep` for `Instance` finds only `AppWidgetManager.GetInstance` and `WorkManager.GetInstance`). The MAUI host instead reaches the page through `MauiProgram.CreateMauiApp()` ← `MainApplication.CreateMauiApp()`.

**F26 — the shipped manifest is smaller than the draft plan assumed, and three plan rows were wrong about it.** `Sähköhinta App.Android/Properties/AndroidManifest.xml` is 13 lines: `installLocation="auto"`, `uses-sdk 31/34`, four permissions (`ACCESS_NETWORK_STATE`, `INTERNET`, `RECEIVE_BOOT_COMPLETED`, `POST_NOTIFICATIONS`) and `<application android:label="SähköSpot.Android" android:theme="@style/MainTheme">`. It has **no** `WAKE_LOCK`, **no** `FOREGROUND_SERVICE`, **no** `org.apache.http.legacy` `uses-library`, **no** `icon`/`roundIcon`/`supportsRtl`/`allowBackup` on `<application>`, and it *does* have `ACCESS_NETWORK_STATE`, which the first MAUI draft dropped. The Stage 3 manifest is now that file minus the generated attributes, and the app label is deliberately kept as `SähköSpot.Android` even though `<ApplicationTitle>SähköSpot</ApplicationTitle>` generates an unused `app_name` string — the launcher title comes from `[Activity(Label = "SähköSpot")]`, and renaming the entry in Settings > Apps is not part of the migration. Consequences for the Part F check: `aapt dump xmltree` should show exactly those four permissions plus whatever the MAUI/AndroidX aars add, and no `allowBackup` (so the platform default, false) — which confirms the note in MAUI10-FACTS-AND-DECISIONS.md U7: Android auto-backup is **not** protecting these settings today, so the settings-preservation test has to be a real upgrade install, never a data wipe.

**Stage 4 — as executed it is three things, all already in the tree:**
1. `fi-FI` culture (F19/D2): set in `MauiProgram.CreateMauiApp()` on the UI thread *and* in `MainActivity.SetLocale()`, which now runs **before** `base.OnCreate`. No `DefaultThreadCurrentCulture`, nothing in `MainApplication` (its comment says why).
2. POST_NOTIFICATIONS: the legacy hand-rolled flow (request code 1001, `Tiramisu` guard, widget re-trigger on grant) is kept, with a comment recording why MAUI's `Permissions` API was not swapped in.
3. Receiver identity: pinned by `Name="com.sahkonhinta.widget.PriceWidgetProvider"` (F21), so the `[Register(DoNotGenerateAcw)]` fallback in Stage 4's plan row is not needed — Part F step 3 confirms it from the merged manifest.

Nothing else changed in Stage 4, so its commit is the verification runbook (Part F, rewritten for the paths that exist on this machine) plus these notes.

### H9 Stage 4 record, the culture probe (F27), and what Stage 5 still owes

**F27 — the culture can only be tested by the settings-entry parse quirk, and that quirk must be preserved.** `MainPage.OnEntryUnfocused` parses the spot-provision field with the *thread* culture (`double.TryParse` / `double.Parse`) and then validates it with `Regex.IsMatch(text, @"[0-9]+(\.[0-9]*)?$")`, i.e. it demands a dot while the culture's decimal separator is a comma. Consequences on the Finnish phone the app ships to: `0,37` always raises the "Anna numeroarvot kahden desimaalin tarkkuudella" alert, and `0.37` is accepted but stored as **37** (the dot read as a thousands separator). That is what the released build does today, so it is kept — but it is also the only *observable* test of the F19 placement, because every decimal comma in the UI looks correct either way on a fi-FI device. Part F step 7 is that probe: type `0.37`, leave the field, `cat` the prefs file, expect `SpotProvision` = `37`. If it reads `0.37`, the page was built before the culture was set and the F19 fix is not working. Fixing the quirk itself is a post-migration change, not a migration step.

**Re-verified toolchain (needed after every VS update):** `.NET SDK 9.0.321`; workloads `maui-windows 9.0.111/9.0.100`, `android 35.0.78/9.0.100` (plus `ios`/`maccatalyst 26.0.9752`, unused) from VS 17.14.37906.3. So the MAUI 9 band is still the ceiling here and **Stage 5b stays blocked** on the VS Installer (10-band workloads) plus `sdkmanager "platforms;android-36" "build-tools;36.0.0"`.

**Two Stage 5 plan items are already settled, and one is now provably unnecessary:**
- Item 1 (bottom tab bar) needs **no work**: `Microsoft.Maui.Controls.dll` 9.0.111 (`lib/net9.0-android35.0`, string-probed) contains `ToolbarPlacement`/`SetToolbarPlacement`, i.e. the AndroidSpecific `TabbedPage` attached property exists, and `MainPage.xaml` line 5 declares that exact xmlns with `ToolbarPlacement="Bottom"`. No Shell conversion.
- Item 2 (`CharacterSpacing` in em) is a visual comparison on device, not a code change.
- Items 3 and 4 (`Frame`→`Border`, `ListView`→`CollectionView`, shared tercile palette, dropping the `ContainsKey` guards) stay optional and are deliberately *not* done while the migration itself is unverified.

**What the developer has to do now:** build `SahkoSpot` in Visual Studio (Debug, the device that carries the Play build), then run Part F steps 1-7 and report the six recorded values — `versionCode=2 versionName=1.1 targetSdk=35`, the merged `<application android:theme>`, the receiver class name, the two prefs files with their element types, the `SpotProvision` probe result, and whether the widget survived the upgrade install. If VS reports compile errors, paste them: Stages 1-4 were written without any build (ground rule 1), so the first real compile is itself a verification step.

### H10 Stage 5 record (2026-12-04): two renames that were silently blocking the compile, and four closed questions

Again static evidence only (ground rule 1): MAUI 9.0.111 reference assemblies/docs and the 9.0.111 sources from `github.com/dotnet/maui`, plus `Xamarin.Essentials` 1.7.0's own `Preferences.android.cs`.

**F28 — two Xamarin.Forms drawing APIs have no same-named MAUI counterpart, and the legacy form would not compile.** `MainPage.xaml.cs`'s chart builder used `Rectangle` and `new Color(c.R, c.G, c.B, a)`:

- `Xamarin.Forms.Rectangle` → **`Microsoft.Maui.Graphics.Rect`** (`Rect(Double, Double, Double, Double)`, in the `Microsoft.Maui.Graphics.xml` doc of 9.0.111). MAUI has no type named `Rectangle` in `Microsoft.Maui.Graphics`; the only `Rectangle` in `Microsoft.Maui.Controls` is `Shapes.Rectangle`, a draw-geometry *element*. `AbsoluteLayout.SetLayoutBounds` takes `Rect`, and the existing `double` locals bind to it unchanged, so this is a pure rename at 9 call sites plus the local `AddYAxisLabel(double, Rect)` signature.
- `Microsoft.Maui.Graphics.Color` has **no `R`/`G`/`B`/`A` members** — its public fields are `Red`/`Green`/`Blue`/`Alpha`, and its four-arg constructor is `Color(Single, Single, Single, Single)`, i.e. floats, while the legacy locals are `double`. So the Forms expression fails on both the member names and the conversion. The compile-clean, behaviour-identical form is **`barColor.WithAlpha(0.28f)`** / **`.WithAlpha(0.85f)`** (`Color.WithAlpha(Single)` returns a copy with a new alpha — exactly what the legacy code did by hand).

Applied at every chart site: translucent bar fill, the luminous top edge, the horizontal guides, and the axis/time/unit labels. Nothing else in the file uses a Forms-only drawing type.

**F29 — correction to F24(c): the two settings keys are stored as a *string*, not a float.** Source of both implementations, `Preferences.android.cs`:

| | Xamarin.Essentials 1.7.0 | MAUI 9.0.111 |
|---|---|---|
| write a `double` | `editor.PutString(key, Convert.ToString(value, CultureInfo.InvariantCulture))` (L76-79) | same (L80-83) |
| read a `double` | `GetString` + `double.TryParse(..., CultureInfo.InvariantCulture)` (L107-110) | same (L130-133) |
| default container | `PreferenceManager.GetDefaultSharedPreferences(context)` | same |
| context source | `IPlatformApplication.Current.Application` | `Android.App.Application.Context` — no host needed, so `Preferences` is safe from the widget/`BootReceiver` worker thread |

That is byte-for-byte the same storage, and the *whole point* of F24's "same file" conclusion survives; only the type claim was wrong. Practical consequences: (i) Part F step 2 now expects a **string** element (`<string name="TaxPercentage">1.23</string>`, value as element text) — a `float` element would be the anomaly, and MAUI's `GetString` would then throw `ClassCastException`, the failure mode in the opposite direction from what the earlier note said; (ii) because the number is written and parsed with `InvariantCulture`, the fi-FI pin (F19) cannot affect the *stored* settings — it only affects UI parsing (F27), which sharpens the culture probe's meaning; (iii) `SettingsStore`'s comments were corrected to match. The `LegacyContainer` fallback stays as cheap insurance.

**F30 — the platform-specific `xmlns` had to change, and `MainPage.xaml` already carries the right one.** Xamarin.Forms wrote `xmlns:android="http://schemas.xamarin.com/xaml/android"`. That URI is **not** declared in MAUI 9.0.111: `src/Controls/src/Core/Properties/AssemblyInfo.cs` has `XmlnsDefinition` attributes only for `…/dotnet/2021/maui`, `…/maui/design` and `winfx/2006|2009/xaml`, and `schemas.xamarin.com` appears in **no** MAUI assembly (scanned, UTF-16 and ASCII, of every `Microsoft.Maui.Controls*.dll` and the build tasks in the NuGet cache). XAML resolves an attached property through `ApplyPropertiesVisitor.GetRealNameAndType` → `XamlParser.GetElementType(new XmlType(namespaceURI, …))`, and an unknown URI ends at `XamlParseException: Type … not found in xmlns …`. The MAUI form — used by dotnet/maui's own 9.0.111 sample `Pages/PlatformSpecifics/Android/AndroidSwipeViewTransitionModePage.xaml` — is:

```xml
xmlns:android="clr-namespace:Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific;assembly=Microsoft.Maui.Controls"
```

`SahkoSpot/MainPage.xaml` line 5 already says exactly that, and line 6 keeps `android:TabbedPage.ToolbarPlacement="Bottom"`. Both the attached property and the enum are in the shipped 9.0.111 docs: `PlatformConfiguration.AndroidSpecific.TabbedPage.ToolbarPlacementProperty` / `SetToolbarPlacement` / `GetToolbarPlacement`, and `…AndroidSpecific.ToolbarPlacement` with `Default`/`Top`/`Bottom`. **Stage 5 item 1 is therefore confirmed closed: bottom tab bar, no Shell, no restructure** — it is now only a visual check.

**F31 — `Frame` and `ListView` really are warning-only, so item 3 stays deferred.** In 9.0.111 `Frame` carries `[Obsolete("Frame is obsolete as of .NET 9. Please use Border instead.")]` (class + `FrameExtensions`) → CS0618 warnings; `ListView` is *not* `[Obsolete]` as a type. Every `Frame` member the Aurora XAML uses exists in MAUI 9 (`BorderColor`, `HasShadow`, `CornerRadius` — and `BoxView.CornerRadius` too), so the XAML loads. Converting 11 `Frame`s and 2 `ListView`s changes layout defaults (padding, divider, recycling, row height) on the exact screens whose parity has to be judged first — the order in the plan is right: parity first, refactor second.

**F32 — `CharacterSpacing` exists in MAUI 9 and is the same property, so item 2 is a visual check only.** `Label.CharacterSpacingProperty = TextElement.CharacterSpacingProperty` in 9.0.111 `Label.cs`; both the Xamarin.Forms and MAUI docs describe the same `double` property. Whether "2.6" renders identically in MAUI's handler is only answerable on the phone, side by side with the Play build.

**Stage 5 as committed:** the `Rect`/`WithAlpha` fixes in `MainPage.xaml.cs` plus the corrected `SettingsStore` comments (F29) and these notes. No `Frame`/`ListView` conversion, no Shell, no palette de-duplication (items 3-4).

**Next is Stage 5b, and it is still blocked on this machine:** the 10-band workloads come from the VS Installer (GUI/UAC), and `sdkmanager "platforms;android-36" "build-tools;36.0.0"` needs the same. Until both land, `net10.0-android36.0` cannot build here (H2, H9), and per H3 no Play update can ship without it.

### H11 Stage 5b pre-flight (2026-12-04): what the MAUI 10 bump really changes

Read from the dotnet/maui sources at tags `9.0.111` and `10.0.130`, the MAUI 9.0.111 Android aar (`res/values/styles.xml`, `res/values-v35/styles.xml`) and developer.android.com / learn.microsoft.com. No build, no TFM change. **The plan's one-line description of Stage 5b (the row H10 added) is wrong: two things change that touch this app.**

**1. The toolchain, not the code, is the blocker.** `net10.0-android36.0` needs (a) the .NET 10 SDK plus 10-band `maui`/`android` workloads — only the Visual Studio Installer can add those to VS 17.14; `dotnet workload install maui` fails here with `NETDL001` (HTTP 403) and `NU1303`, and `dotnet new maui -f net10.0` with `NU1103`, because no 10-band workload manifest is installed — and (b) `sdkmanager "platforms;android-36" "build-tools;36.0.0"`: the SDK here has platforms 31–35 and build-tools 32.0.0/35.0.0, and a missing platform surfaces as `XA5207`. (b) also needs `ANDROID_HOME`/`JAVA_HOME` set, which they are not in a plain shell. JDK 17.0.14 serves both bands.

**2. Edge-to-edge behaviour changes twice over, and this is a UI-parity risk for the Aurora screens.**
- MAUI 9.0.111 never touches window decor in `MauiAppCompatActivity.OnCreate`; the opt-out is a *resource*: the Core aar's `res/values-v35/styles.xml` sets `android:windowOptOutEdgeToEdgeEnforcement` to `?attr/maui_edgetoedge_optout`, and `Maui.MainTheme.Base` sets that attr `true`. That is why our `MainTheme` → `Maui.MainTheme.NoActionBar` chain (Stage 3) still lays out like Xamarin.Forms at targetSdk 35.
- MAUI 10.0.130's `MauiAppCompatActivity.OnCreate` calls **`WindowCompat.SetDecorFitsSystemWindows(Window, false)`** unconditionally right after `base.OnCreate` — MAUI 10 opts *into* edge-to-edge at every TFM — and the 10.0.130 Core resources have **no `values-v35` folder** at all (only the `maui_edgetoedge_optout` attr remains, in `values/attr.xml` and `Maui.MainTheme.Base`).
- Independently, Android 16 disables `windowOptOutEdgeToEdgeEnforcement` for apps targeting API 36, so the MAUI 9 chain would be inert at Stage 5b anyway.
- Consequence to check on the device after the bump: the HINNAT page content and the bottom tab bar can be laid out under the status bar and the gesture pill.
- **The MAUI 10 remedy, and it is a code change, not a check** (learn.microsoft.com *Safe area layout*, net-maui-10.0 moniker; source-checked at 10.0.130): MAUI 10 adds a `SafeAreaEdges` property (`Microsoft.Maui.SafeAreaEdges` enum: `None`/`SoftInput`/`Container`/`Default`/`All`) on `ContentPage`, `Layout`+derived, `ScrollView`, `ContentView` and `Border`. Per-control defaults: `ContentPage` → **`None`** (edge-to-edge; `ContentPage.cs` L211 `SafeAreaEdgesDefaultValueCreator` returns `SafeAreaEdges.None`), `Layout` → `Container` (L375), `ContentView`/`Border` → `None`, `ScrollView` → `Default` which is a **no-op on Android**. Docs, verbatim: "*In .NET 9, `ContentPage` on Android behaved similar to `Container` … In .NET 10, `ContentPage` defaults to `None` … If you want .NET 9 behavior in .NET 10, explicitly set `ContentPage.SafeAreaEdges="Container"`.*"
- For this app that means one attribute on each of the two pages: `MainPage.xaml` L131 (`HINNAT`) and L335 (`ASETUKSET`) become `<ContentPage … SafeAreaEdges="Container">`. Their direct child is a `ScrollView` (Android no-op) wrapping a `StackLayout` (already `Container` by default), so the page-level attribute is the right first move; if content still overlaps, set it on the inner `StackLayout` too. Do **not** use `None` — that is the new edge-to-edge look, not parity.
- **Sequencing constraint:** `SafeAreaEdges` does not exist in MAUI 9 (`ContentPage.cs` at 9.0.111 has no such member, and `src/Controls/src/Core/SafeAreaElement.cs` is 404 at 9.0.111), so the attribute cannot be prepared in advance — it must land in the *same* commit as the TFM change, or the MAUI 9 build breaks on an unknown property.

**3. `MainActivity.SetTheme(Resource.Style.MainTheme)` interacts with a new MAUI 10 switch.** In 10.0.130 the host picks `Resource.Style.Maui_Material3_Theme_NoActionBar` or `Maui_MainTheme_NoActionBar` from `RuntimeFeature.IsMaterial3Enabled`; our `SetTheme` override replaces that choice. `IsMaterial3EnabledByDefault` is `false` in 9.0.111 and 10.0.130, so keep Material 3 off for pixel parity, and if it is ever enabled, do it through the runtime-config switch, not by re-parenting `MainTheme`.

**4. New CS0618 warnings arrive with 10 - but the first batch already exists today.** `ListView` gains `[Obsolete("ListView is deprecated. Please use CollectionView instead.")]` in 10.0.130 (`src/Controls/src/Core/ListView/ListView.cs` L19). `Frame` is **already** obsolete at 9.0.111 — that message string is present in the offline workload assembly `C:\Program Files\dotnet\library-packs\Microsoft.Maui.Controls.Core.9.0.111.nupkg` → `Microsoft.Maui.Controls.dll`, and it is the only obsolescence message in it, which is also why `ListView` has none at 9. So the 11 `Frame` sites in `MainPage.xaml` are a MAUI 9 warning, not a Stage 5b one, and Stage 5b only adds the 2 `ListView` sites. Neither the plan nor the csproj adds `<NoWarn>0618</NoWarn>` (nothing installed sets it either) — see H14 for the mapping and why the warnings stay visible. A fourth batch, `Page.DisplayAlert` and `Application.MainPage`, is in H20; one of those renames is a 10-only API like `SafeAreaEdges`, so the same "cannot be prepared early" rule applies.

**5. What does *not* change** (checked at 10.0.130):
- `Preferences`: same `PreferenceManager.GetDefaultSharedPreferences(...)`, same `PutString(key, Convert.ToString(value, CultureInfo.InvariantCulture))` for a `double`, same `GetString` + `double.TryParse(…, InvariantCulture)` read (that file's `PutFloat` is the `float` overload). **F29's continuity conclusion holds after the bump.**
- `PlatformConfiguration.AndroidSpecific.TabbedPage.ToolbarPlacement` is still present and not obsolete → `android:TabbedPage.ToolbarPlacement="Bottom"` survives (F30 stays true at 10).
- `MainTheme`, `MainTheme.Base`, `MainTheme.NoActionBar`, `AppTheme`, `AppTheme.NoActionBar` all still exist in the 10.0.130 Core `styles.xml` as aliases of the `Maui.MainTheme*` styles, so the Stage 3 re-parenting stays valid.

**6. The dates that make Stage 5b mandatory (checked 2026-12-04).** Target API 35 was the Play bar until **2025-08-31**; target API 36 has been required for new apps and updates since **2026-08-31** (extension requests closed 2026-11-01). .NET 9 support ended **2026-11-10** and `9.0.111` (2025-12-08) is the last MAUI 9 patch; MAUI 10 GA was 2025-11-11 with `10.0.130` current (2025-12-02), and .NET 10 LTS runs to 2028-11-14. VS 2022 17.12+ builds `net10.0-android` with the non-fatal `Net10NotCompatibleWithVS17` warning; VS 2026 is the supported IDE. **The MAUI 9 build in this repo is a parity harness, not a shippable artifact.**

### H12 Static audit of the migrated tree (2026-12-04): the AndroidResource question is settled without a build

Everything below was checked by reading MSBuild sources and diffing files - no restore, no build.

**1. `MainPage.xaml` is a 2-line diff from the legacy file.** `git diff --no-index` over the two copies reports only the two `xmlns` changes (F30). Both files are 391 lines, and the element census is identical in the two trees: `Frame` 11, `ListView` 2, `ViewCell` 2, `BoxView` 7 (self-closing), `ContentPage` 2 (opened at L131 `HINNAT` and L332 `ASETUKSET`), `ScrollView` 2, `StackLayout` 21. So UI parity work is genuinely a device check, not a rewrite.

**2. Every resource key and font name resolves.** All 16 `{StaticResource …}` keys used in the XAML exist among the 18 `x:Key`s in `TabbedPage.Resources` (`AmberColor` and `VioletColor` are defined but unused, in both trees). The three `FontFamily` values used in XAML - `Inter`, `SpaceGroteskBold`, `SpaceGroteskSemiBold` - are covered by the six `ConfigureFonts` aliases in `MauiProgram.cs`, which match the legacy `[assembly: ExportFont(…, Alias = …)]` list in `Sähköhinta App/AssemblyInfo.cs` 1:1 (Stage 2 record, H7). That legacy `AssemblyInfo.cs` is correctly *not* migrated: `[ExportFont]` has no MAUI equivalent and `[XamlCompilation]` is the default.

**3. All 22 migrated Android resources are picked up automatically - no explicit `AndroidResource` items needed.** The chain, with sources:
- `Microsoft.Maui.Controls.SingleProject.Before.targets` L10 sets `EnableDefaultAndroidItems=false`, and L41 sets `MonoAndroidResourcePrefix=$(AndroidProjectFolder)Resources` (i.e. `Platforms/Android/Resources`).
- `Microsoft.Maui.Controls.Globs.props` L44-53 then re-adds `AndroidResource Include="$(MonoAndroidResourcePrefix)/*/*.xml|/*/*.axml|/*/*.png|/*/*.jpg|/*/*.gif"` plus `…/font/*.ttf|*.otf|*.ttc` and `…/raw/*`.
- Every migrated file sits at depth 2 (`Resources\<type>\<file>`) with a `.xml` or `.png` extension, so each one matches. Watch the one gap in that glob: **`*.webp` is not included** - if a webp icon is ever added, it needs an explicit `AndroidResource` item.
This is why `SahkoSpot.csproj` deliberately contains no resource items for them (the "Images" comment in the csproj quotes the glob list; line numbers there drift, so quote it, not the line number).

**4. The `.sln` change is purely additive.** `git diff master..HEAD -- "Sähköhinta App.sln"` = 20 insertions, 0 deletions: the `SahkoSpot` `Project(...)` entry plus its 18 configuration rows. All three legacy project rows and their configuration rows are untouched, so the Xamarin build still works (ground rules 5 and 6). Consequence worth knowing in Visual Studio: the `Debug|iPhone`/`Release|iPhone(Simulator)` solution configurations still exist and map the MAUI project to `Debug|Any CPU`/`Release|Any CPU`, while the legacy iOS project stays in the solution but is not buildable on Windows. Work in `Debug|Any CPU` with **SahkoSpot as the startup project**; if VS complains about the iOS project, right-click → Unload (that is a local action, not a repo change - the iOS rows come out at Stage 7, see Stage 7 note above).

**5. Two legacy files stay where they are, and the earlier reasoning still holds.** `Resources/layout/simple_widget_layout.xml` is tracked but absent from the legacy csproj's `AndroidResource` list and referenced nowhere (re-verified: `git grep simple_widget_layout` over the legacy tree hits nothing outside `Resource.designer.cs`), so moving it into `Platforms/Android/Resources` would *newly* compile an XML the app never used. The four `Assets/*.ttf` fonts (BebasNeue, VELLINE, Joynoted, IndieFlower) are `EmbeddedResource` in the legacy csproj but are none of the six font aliases and appear nowhere in code or XAML. Both are already covered by F9 and D5; no new decision needed.

**6. The implicit-`using` question, closed against the same offline files** (`Microsoft.Maui.Controls.Globs.props` L10-55, `Microsoft.Maui.Controls.Build.Tasks.After.targets` L10-14). With `ImplicitUsings=enable` (csproj L27) the MAUI SDK adds the Controls/Graphics/hosting namespaces itself, tagged `Sdk="Maui"`; its *platform*-flavoured usings are removed again unless `MauiEnablePlatformUsings=true`. Nothing in that set is `Microsoft.Maui.Controls.Platform`, which is where `Resource` lives, so the explicit `global::Microsoft.Maui.Controls.Platform` qualification H8 introduced in `NotificationHelper.cs` and `PriceWidgetProvider.cs` is required, not stylistic. Every platform/service file also carries its own explicit `using` block (audited: `MainActivity`, `MainApplication`, `NotificationHelper`, `PriceWidgetProvider`, `WidgetUpdateService`, `Services\PriceDataService`, `Services\SettingsStore`, `MauiProgram`), so the audit does not depend on what the SDK injects.

**7. Every `@resource` the Android side names is defined, and the manifest needs no item either.** Census over `Platforms\Android\AndroidManifest.xml`, `Resources\values\*`, `layout\widget_layout.xml`, `drawable\*`, `mipmap-anydpi-v26\*` and `xml\widget_info.xml`: the `@`-references are `@color/colorAccent|colorPrimary|colorPrimaryDark|launcher_background` (all four defined in `values\colors.xml`), `@style/MainTheme` (defined in `values\styles.xml`), `@string/widget_description` (defined in `values\strings.xml`), `@drawable/chart_background|ic_widget_refresh|price_card_background|widget_background`, `@layout/widget_layout` and `@mipmap/launcher_foreground` — every one resolves to a file in the glob set above. From C#, the only resource references are `Resource.Layout.widget_layout`, `Resource.Drawable.ic_stat_electric` and six `Resource.Id.*` (`widget_container`, `current_price_value`, `current_time`, `update_time`, `price_chart`, `widget_refresh`) — all six are `android:id="@+id/…"` elements in `layout\widget_layout.xml`, the file `RemoteViews` is built from. Nothing references `appicon`, `MauiSplashScreen` or `simple_widget_layout`.
   The manifest needs no csproj item because `SingleProject.Before.targets` L40 sets `AndroidManifest=$(AndroidProjectFolder)AndroidManifest.xml` when that file exists — the same mechanism that relocates `MonoAndroidResourcePrefix` (H12 §3). The Android SDK's own default-item file (`Microsoft.Android.Sdk.Windows 35.0.78\Sdk\AutoImport.props` L30-39) has the same one-level globs *plus* `*.webp`, but `EnableDefaultAndroidItems=false` switches that file off, so it is MAUI's shorter list that governs here.

**8. No ambiguous-type risk from the two `Price` types, and the XAML↔code-behind surface is three members.** `Price.cs` declares `Price` + `RootObject` in `Sahkonhinta_App`; `Services\PriceDataService.cs` declares `Price` + `DayPriceData` in `Sahkonhinta_App.Services` - the same shape the legacy shared project has, and `MainPage.xaml.cs` (which imports `Sahkonhinta_App.Services`) avoids CS0104 by writing `Services.Price currentPrice` at L129. Cross-checking `MainPage.xaml` against `MainPage.xaml.cs`: 35 `x:Name`s, of which exactly three exist as fields - `priceListView`, `priceListViewTomorrow`, `chartFrame` - and the only unpaired name, `priceFieldToday` (L288), is inside a commented-out line in both trees. Any later `Frame`→`Border` / `ListView`→`CollectionView` conversion only has to keep those three working (H14).

### H13 The legacy app never embedded its UI fonts (2026-12-04): typography is the one expected visual difference

Sources, all read without building: the local NuGet cache (`xamarin.forms/5.0.0.2196/buildTransitive/*.props`), `C:\Program Files\dotnet\sdk\9.0.321\Sdks\Microsoft.NET.Sdk\targets\Microsoft.NET.Sdk.DefaultItems.props`, `git log --all -p` on both legacy csproj files, and the Xamarin.Forms sources at tag `release-5.0.0-sr17` (`Xamarin.Forms.Core/FontRegistrar.cs`, `Xamarin.Forms.Core/ExportFontAttribute.cs`, `Xamarin.Forms.Platform.Android/EmbeddedFontLoader.cs`).

**1. How `ExportFont` resolves a file.** `FontRegistrar.cs` (XF 5) L13/L15 stores `(ExportFontAttribute, Assembly)` pairs and L51-68 loads them with `assembly.GetManifestResourceNames()` / `GetManifestResourceStream(...)` - i.e. the `.ttf` must be a **manifest resource of the same assembly that declares the attribute**, and nothing looks at Android `assets/` (the Android `EmbeddedFontLoader` copies `font.ResourceStream`, which came from that stream). MAUI 9's `FontRegistrar.cs` (tag `9.0.111`) does the same (`GetEmbeddedResourceStream`, L58-63) and its `GetFont` swallows any load failure with `LogWarning(ex, "Unable to load font '{Font}'.", font)` (L69-71) and caches `null` (L74) - no exception escapes, the label just gets the platform default typeface.

**2. In this repo the backing resource does not exist.** The six attributes are in the *shared* project (`Sähköhinta App/Sähköhinta App/AssemblyInfo.cs` L6-11), and the six `.ttf` files sit in that project's `Fonts/` folder. That csproj is `Microsoft.NET.Sdk` / `netstandard2.0`, 22 lines, with **no `EmbeddedResource` item anywhere**. The .NET SDK's default items embed only `**/*.resx` (`Microsoft.NET.Sdk.DefaultItems.props` L37) and put every other file in `None` (L43) - `None` is neither embedded nor packaged. Xamarin.Forms' own default items add only `**\*.xaml` and `**\*.css` (`Xamarin.Forms.DefaultItems.props` L3-9); a grep for `ttf` across every `.props`/`.targets` shipped by `xamarin.forms` 5.0.0.2196 and 5.0.0.2515 returns nothing. There is no `Directory.Build.props` or `.targets` anywhere in the repo (`git ls-files`). `git log --all -p` over the shared csproj has never contained an `EmbeddedResource`/`ttf` line.

**3. The four decorative fonts are dead in a second way.** They are `EmbeddedResource` in the *Android* csproj (L81-84: `Assets\BebasNeueRegular.ttf`, `Joynoted Demo.ttf`, `VELLINE.ttf`, `IndieFlower-Regular.ttf`) although the project sets `MonoAndroidAssetsPrefix=Assets` (L18) - so they are *not* APK `assets/` entries either, and no code reads them as manifest resources. The only native typeface call is `Typeface.Create("sans-serif-condensed", TypefaceStyle.Bold)` in `NotificationHelper.cs` L113. Confirms D5/F9: no action.

**4. What that means for parity.** On the evidence in this repo, the shipped app rendered the XAML sizes/weights/`CharacterSpacing` in the **Android default face** (Roboto), not SpaceGrotesk/Inter. The MAUI build really does embed the six files (`<MauiFont Include="Resources\Fonts\**" />`, csproj L102; the copies are SHA256-identical to the legacy `Fonts/` files, verified for all six) and registers the three aliases the XAML actually uses - 17 uses, identical counts in both trees: `SpaceGroteskSemiBold` ×8, `SpaceGroteskBold` ×7, `Inter` ×2 (the other three aliases, `SpaceGrotesk`/`InterSemiBold`/`InterBold`, are defined but unused in both trees). So typography is the single place where the migration is expected to look **different from, and closer to the 2022 design intent than, the shipping app**.

**5. Part F addition.** Compare the HINNAT header (`SähköSpot`, `FontSize="34"`, `CharacterSpacing="-1"`), the big price (`FontSize="38"`) and the price-list rows against the installed Play build. If the MAUI build shows a geometric face where the Play build shows Roboto, that is H13 (a latent legacy bug the migration fixes), **not** a migration regression. The developer then chooses: keep the real fonts (recommended - `CharacterSpacing="-1"` reads like tuning done against SpaceGrotesk) or delete the six `AddFont` calls and the `MauiFont` glob to reproduce the shipped look exactly. Either way, `adb logcat | Select-String "Unable to load font"` is the fastest check that no file-name/alias pair is mistyped.

### H14 Deferred `Frame`→`Border` and `ListView`→`CollectionView` conversions: exact mapping, and why the MAUI 10 obsolete warning is not a blocker

Counted in `SahkoSpot/MainPage.xaml` (identical in the legacy file, H12): **11 `<Frame>`** (one of them `TargetType="Frame"` in a `Style` at line 89, so 10 elements + 1 style) and **2 `<ListView>`**. `MainPage.xaml.cs` only touches `priceListView.ItemsSource`/`.IsVisible`, `priceListViewTomorrow.ItemsSource`/`.IsVisible` and `chartFrame.IsVisible` — all three members exist on `Border` and `CollectionView` too, so both conversions are **XAML-only**, no code-behind changes.

Attribute census in this app (from the opening tags):

| Used in the app | `Frame`/`ListView` (MAUI 9, works) | `Border`/`CollectionView` equivalent |
| --- | --- | --- |
| `CornerRadius="28/14/25"` | `Frame.CornerRadius` (bindable, `Frame.cs` at `9.0.111`) | `Border.StrokeShape` → `<Border.StrokeShape><RoundRectangle CornerRadius="…"/></Border.StrokeShape>` (Shapes namespace). `Border` has **no** `CornerRadius` property. |
| `BorderColor="#405EEAD4"`, `{StaticResource CardBorderColor}` | `Frame.BorderColor` (a `Color`) | `Border.Stroke` (a **`Brush`**, not a `Color`) — a `Color`-typed `StaticResource` does not slot in without wrapping it in a `SolidColorBrush`. |
| `HasShadow="False"` | `Frame.HasShadow` | no equivalent: `Border` has no shadow unless a `VisualElement.Shadow` is set, which is the *default* state — so `HasShadow="False"` simply disappears. |
| `HasShadow` left at default (`True`) on the 6 `CardStyle` frames | a card elevation shadow | **nothing** — the card shadow vanishes unless a `Shadow` is added. This is the visible risk that makes the conversion non-mechanical. |
| `BackgroundColor`, `Padding`, `Margin`, `Grid.Column`, `x:Name`, `IsVisible`, `Frame.Background` (line 150-157) | `Frame` | identical on `Border` (`Padding` is on `Border`; `Background` comes from `VisualElement`). |
| `Style="{StaticResource CardStyle}"` | `Style TargetType="Frame"` | the style itself must be retargeted to `Border` — a `Style` with the wrong `TargetType` is an exception at runtime, not a warning. |
| `SeparatorVisibility="None"` | `ListView` | **no equivalent.** Source-checked at tag `9.0.111`: `CollectionView.cs` is an empty subclass of `ReorderableItemsView`, and the whole chain (`ItemsView`, `GroupableItemsView`, `ReorderableItemsView`, `SelectableItemsView`) exposes `ItemsSource`, `ItemTemplate`, `EmptyView`/`EmptyViewTemplate`, `ItemsUpdatingScrollMode`, `Horizontal/VerticalScrollBarVisibility`, `RemainingItemsThreshold*`, `InfiniteScrolling`, `IsGrouped`, `Group{Header,Footer}Template`, `SelectionMode`, `SelectedItem(s)`, `SelectionChangedCommand(-Parameter)`, `CanMixGroups`, `CanReorderItems` — **no `Separator*` member at all**. The attribute is dropped and the device check has to confirm no dividers appear. |
| `HasUnevenRows="True"` | `ListView` | `ItemSizingStrategy="MeasureAllItems"` (with the default vertical `ItemsLayout`); docs-level mapping, not source-verified. |
| `ViewCell` wrapper (2 uses) | `ListView.ItemTemplate` | dropped — `CollectionView` templates place the view directly. |
| `VerticalOptions="FillAndExpand"` | accepted | accepted (`Expand` is legacy-but-valid in MAUI); no change needed. |

**Why it is still deferred.** The conversions change rendered defaults (card shadow, corner clipping, row recycling), so they belong in a commit that can be judged at the device — and the ground rules forbid building here. Nothing forces them, and the two controls are not even in the same state. Class-declaration attributes, from `src/Controls/src/Core/Frame/Frame.cs` and `src/Controls/src/Core/ListView/ListView.cs`:

| | `9.0.111` | `10.0.130` |
| --- | --- | --- |
| `Frame` | `[Obsolete("Frame is obsolete as of .NET 9. Please use Border instead.")]` | same attribute |
| `ListView` | **no attribute** | `[Obsolete("ListView is deprecated. Please use CollectionView instead.")]` |

Two consequences worth stating before the developer sees a build log:

- **The `Frame` warnings arrive with the current MAUI 9 build, not with Stage 5b** (F31 already noted this; the table above is the source-level proof). Compiled XAML emits C# that names `Frame`, so all 11 uses (10 elements + the `Style TargetType="Frame"` at line 89) surface as `CS0618`. `Microsoft.Maui.Sdk` and the MAUI `.props`/`.targets` on this machine contain no `NoWarn` for `0618` (searched across every MAUI `*.props`/`*.targets` under `C:\Program Files\dotnet\packs` and `…\sdk`), and `SahkoSpot.csproj` adds none. Expect them; do not "fix" them by silencing `0618` globally, because that also hides the `ListView` ones that Stage 5b adds.
- Neither warning fails the build: `SahkoSpot.csproj` sets no `TreatWarningsAsErrors` and no `WarningsAsErrors`.

So Stage 5b is not gated on these conversions, and they can stay after Stage 6 as long as the warnings are reviewed, not ignored.

### H15 Toolchain inventory for Stage 5b (measured on this machine, 2026-12-04)

Re-checked with `dotnet --info`, `dotnet workload list`, and direct `Test-Path` against the SDK folder — this is the exact gap the developer has to close in Visual Studio Installer (UAC):

| Need | Now | Stage 5b needs |
| --- | --- | --- |
| .NET SDK | `9.0.321` at `C:\Program Files\dotnet\sdk\9.0.321` | a 10-band SDK (e.g. `10.0.1xx`); `10.0.104` is in the NuGet fallback folder, so VS has started offering it |
| MAUI workload | `maui-windows 9.0.111` | `maui` ≥ 10.x band |
| Android workload | `android 35.0.78` | ≥ 36 band |
| Android SDK platform | `platforms\android-31…35` (`C:\Program Files (x86)\Android\android-sdk`) | `platforms;android-36`, else `XA5207` |
| Android build-tools | `32.0.0`, `35.0.0` | `build-tools;36.0.0` (also the version Part F's `aapt` line should use) |
| JDK | `openjdk\jdk-17.0.14` | keep 17; MAUI 10 accepts it |
| VS | `17.14.37906.3` | can build `net10.0-android` with the non-fatal `Net10NotCompatibleWithVS17` warning; VS 2026 is the supported IDE |

Two extra notes from the same inspection:
- `C:\Program Files\dotnet\sdk\9.0.321\Sdks` still contains only the **9.x** MAUI SDKs (`Microsoft.Maui.*` 9.0.111) — the 10-band SDKs arrive with the workload, not with the csproj edit.
- `cmdline-tools\12.0\bin\sdkmanager.bat` prints `Warning: Found corrupted package.xml at C:\Program Files (x86)\Android\android-sdk\package.xml` (the global SDK metadata file, not a package). If `sdkmanager` refuses to install API 36, that file is the first suspect: move it aside and let the tool regenerate it. Do not hand-edit it.

### H16 What Stage 6 and Stage 7 still need (so they are not invented under pressure)

**Stage 6 (Release/Play parity) — build-side only; the Play Console work stays out of scope (ground rule 7).**
1. Signing: the legacy app was signed by Play App Signing. A MAUI Release build needs a keystore the developer owns; a **debug** keystore APK cannot upgrade-install over the Play build (`INSTALL_FAILED_UPDATE_INCOMPATIBLE`, D8). Decide once: a new keystore + upload key, or the previous keystore if it still exists. This is the only step that can wipe `SharedPreferences`, and it must not be done before step 2 of Part F.
2. Release-only build settings that are off in Debug and therefore untested here — **and the defaults are not "nothing":** a plain `Release` build trims *and* AOT-compiles. Measured from the installed SDK in H17: `PublishTrimmed=true` + `AndroidLinkMode=SdkOnly` + `TrimMode=partial` (warnings suppressed) + `RunAOTCompilation=true` + `AndroidEnableProfiledAot=true`, and the output is an `.aab` (plus an extra `.apk`). Our reflection surface is `dynamic` in `MainPage.xaml.cs` (L34-35, L396) and `JsonConvert`/`JObject` over `List<Services.Price>` and `WidgetData` in `Platforms\Android\PriceWidgetProvider.cs` (L291-301, L399, L418); the POCOs live in our own assembly, which `TrimMode=partial` roots rather than trims, so the default is *expected* to survive — but that is exactly F14 and it is a device check, not a reading. Recommended order: build the parity Release with `-p:PublishTrimmed=false -p:RunAOTCompilation=false` so the UI/widget/settings checks are not confounded, then build with the SDK defaults and re-check the widget end-to-end on that artifact (it is the reflection-heavy path: JSON in, JSON out, `RemoteViews`). A Release APK is not debuggable, so probes 2/3 of `part-f-checks.ps1` cannot read its prefs — take that diff from the Debug build, which is the upgrade source anyway. Do not put either property in the csproj: apply them temporarily — on the build line, or in a throwaway `Directory.Build.props` (Stage 6 has the snippet) — and committing them would silently change what "Release" means for the next person.
3. `AndroidManifest` release parity: no `allowBackup` anywhere (U7), so nothing to carry over. Re-run the merged-manifest check on the **release** APK, not just the debug one.
4. Versioning is already correct and must not move again: `ApplicationVersion=2`, `ApplicationDisplayVersion=1.1`.

**Stage 7 (legacy removal) — hard preconditions, in order:**
1. Part F passed on a device, including the settings-preservation and widget-survival checks.
2. A Release/Play-capable MAUI build exists (Stage 6), because after Stage 7 the legacy project is no longer buildable as a fallback.
3. Then, and only then: remove the three legacy projects from `SähköSpot.sln`, `git rm` the two legacy project folders (keep the `.iOS` folder decision explicit — it is out of scope and currently still in the repo), and drop the Stage-3 compatibility aliases in `Platforms/Android/Resources/values/styles.xml` once nothing references `MainTheme`/`MainTheme.Base` any more (the aliases exist only for the legacy theme name; H11 says `Maui.MainTheme.NoActionBar` itself must stay).
4. The legacy `Fonts/` folder can be deleted with the legacy project; the MAUI copies under `Resources/Fonts/` are the ones in use (H13). If the developer decides to reproduce the shipped look instead, delete the six `AddFont` calls and the `MauiFont` glob, not the files.

### H17 Release-mode defaults, measured from the installed Android SDK (2026-12-04)

Read out of `C:\Program Files\dotnet\packs\Microsoft.Android.Sdk.Windows\35.0.78` (the workload band this machine builds with) — `targets\Microsoft.Android.Sdk.DefaultProperties.targets`, `tools\Xamarin.Android.Common.targets`, `tools\Xamarin.Android.Aapt2.targets`. `SahkoSpot.csproj` sets none of these, so they are what VS will actually do in `Release`.

| Behaviour | Debug | Release | Where |
|---|---|---|---|
| `AndroidLinkMode` | `None` | `SdkOnly` | DefaultProperties L60, L82 |
| `PublishTrimmed` | unset (L80 needs `AndroidLinkMode=SdkOnly/Full`, L81 needs Release) | **true** | L80-82 |
| `TrimMode` | — | `partial` (only `AndroidLinkMode=Full` makes it `full`) | L85-86 |
| `SuppressTrimAnalysisWarnings` | — | `true` unless `TrimMode=full` | L87-88 |
| `RunAOTCompilation` | false | **true** | L94 |
| `AndroidEnableProfiledAot` | — | `true` when AOT is on | L100 |
| `UseInterpreter` | `true` | unset ⇒ false | L61 |
| `EmbedAssembliesIntoApk` | false | `true` | L64 |
| package format | `apk` | **`aab` primary + extra `apk`** (`AndroidPackageFormats=aab;apk`) | L66; Common.targets L256-260 |

Consequences that matter here:

1. **"Release build" silently changes two runtime variables at once** (trimming and AOT). Since F14 is about `dynamic` + `JsonConvert`, do the first on-device Release run with `-p:PublishTrimmed=false -p:RunAOTCompilation=false`, then re-check the widget end-to-end on a default-settings build (that is the reflection-heavy path). Both switches together also avoid `XA1030` (AOT without trimming, L98).
2. **A Release build produces a `.aab` as its primary artifact** and an extra `.apk` for installing (Common.targets L257, L2552). Part F probe 4 reads an `.apk`: `aapt` (v1) cannot dump the bundle's manifest, because Aapt2.targets L208 switches the bundle to protobuf resource format. `aapt2 dump xmltree --file base/manifest/AndroidManifest.xml <bundle>` is the bundle route. `part-f-checks.ps1` now prints that hint instead of failing. A Release APK is also **not debuggable**, so probes 2/3/3b cannot read its `shared_prefs` — take that diff from the Debug build.
3. **Signing property names, for the record:** unless `AndroidKeyStore=True`, the SDK signs with `%LocalAppData%\Xamarin\Android\debug.keystore` (Common.targets L679, L2400-2428) — with `True` it reads `AndroidSigningKeyStore`, `AndroidSigningStorePass`, `AndroidSigningKeyAlias`, `AndroidSigningKeyPass` (L2432-2441). None of those are set here and **no `debug.keystore` exists on this machine yet** (checked `%LocalAppData%\Xamarin\Android`, `%LocalAppData%\Xamarin`, `%USERPROFILE%\.android`), so the first VS build creates it. That key is not the Play upload key ⇒ D8's `INSTALL_FAILED_UPDATE_INCOMPATIBLE` is waiting; keep the four signing properties out of the repo.
4. Nothing has been built on this machine at all yet (`SahkoSpot\bin` does not exist), so every Part F probe that needs an APK is a post-VS-build step, not something that can be checked now.
5. **There is no Java-level shrinking or obfuscation, in either configuration**, so nothing else renames Java classes in Release (which is what would have made H18 much worse). Measured in the same SDK: `AndroidLinkTool` is never assigned a default (`Microsoft.Android.Sdk.DefaultProperties.targets` has no mention of it; `Xamarin.Android.Common.targets` L247 only rewrites `proguard`→`r8` when desugaring is on), and `Xamarin.Android.D8.targets` L28-29 computes `_UseR8` as True **only** if `AndroidLinkTool == r8` with a `_ProguardProjectConfiguration`, or `AndroidEnableMultiDex == True`. With `_UseR8=False` the `R8` task (L56-57) is skipped, so shrinking/obfuscation is off and no `mapping.txt` is produced (`AndroidCreateProguardMappingFile` needs `AndroidLinkTool == r8`, L253). The .NET-level trimming in the H17 table affects **IL**, not Java class names — so the only Java-name change in this migration is the md5/assembly-name one in H18.

### H18 The one Java class name that is *not* pinned: `WidgetUpdateWorker` (found by static diff, 2026-12-04)

Everything in the "must never change" table is pinned except this. `Platforms\Android\PriceWidgetProvider.cs` L23 carries `[BroadcastReceiver(..., Name = "com.sahkonhinta.widget.PriceWidgetProvider")]`, which is why the launcher keeps the placed widget after an upgrade install. `Platforms\Android\WidgetUpdateService.cs` L12 (`public class WidgetUpdateWorker : Worker`) has **no** `[Register]` and no `Name =` — and neither did the legacy file (verified: the legacy `WidgetUpdateService.cs` has the same bare declaration at its L12). So in both apps the worker's Java name is the Android-callable-wrapper name, which is "the MD5SUM of the assembly-qualified name of the type" (Xamarin.Android ≥ 5.1, same rule in .NET for Android; docs: *Android Callable Wrappers*, *Working with the Android Manifest*). The assembly name changes in this migration:

| | assembly name | source |
|---|---|---|
| legacy | `Sahkonhinta_App.Android` | `Sahkonhinta App.Android.csproj` L10 `<AssemblyName>` |
| MAUI | `SahkoSpot` | no `<AssemblyName>` in `SahkoSpot.csproj`, so it is the project file name |

Same namespace, same class name, different assembly ⇒ **different md5 package for the worker's callable wrapper**.

What is *not* a problem: `MainActivity`, `MainApplication` and `BootReceiver` are also unpinned/md5-named, but their manifest entries are regenerated inside the new APK, so they are consistent by construction. Nothing in the manifest or in a `PendingIntent` names the worker.

What might be: the worker's class name is *stored* in two places that both survive an upgrade install — WorkManager's own Room database, and the OS `JobScheduler` job that WorkManager registers (`SystemJobService` + the worker class). If the persisted row still names the old md5 class, the 15-minute widget refresh can die right after the update, and the obvious healing path does not work: `WidgetUpdateScheduler.ScheduleWidgetUpdates` calls `EnqueueUniquePeriodicWork(WorkTag, ExistingPeriodicWorkPolicy.Keep, …)` (`WidgetUpdateService.cs` L65-68), and `Keep` means "leave the existing request alone" — so opening the app or the `ACTION_MY_PACKAGE_REPLACED` broadcast keeps the stale request instead of replacing it.

**Status: hypothesis, not a measured failure.** This is a Part F device check, not a code change: run `part-f-checks.ps1` probe **3c** (`dumpsys jobinfo` filtered to this package / `md5` / `WidgetUpdateWorker`) after the upgrade install, then confirm `widget_updated` in probe 3 keeps advancing on its own over a 15-minute window with the app closed, with the logcat filter that probe prints. If it is clean, nothing to do.

**If it is broken, the minimal fix** is one word: `ExistingPeriodicWorkPolicy.Keep` → `Replace` at `WidgetUpdateService.cs` L67. That re-registers the request with the current class name and makes any future rename self-healing. The alternative — `[Register("com.sahkonhinta.widget.WidgetUpdateWorker", …)]` on the class — looks tidier (it matches the CLAUDE.md worker id) but does **not** heal an already-persisted stale row, and it adds a new id that can never change again. Prefer `Replace`; do not make either change before probe 3c has been read, because a speculative edit here is exactly the kind of Stage-3 drift the parity check exists to catch.

### H19 The page constructor's `Dispatcher.Dispatch`: provenance verified in MAUI 9 *and* 10 (source read 2026-12-04)

Stage 2 turned the legacy `Device.BeginInvokeOnMainThread(...)` (`Sähköhinta App\Sähköhinta App\MainPage.xaml.cs` L66-69) into `Dispatcher.Dispatch(...)` on the page itself (`SahkoSpot\MainPage.xaml.cs` L75-78), and the comment there said the page's `IDispatcher` is "guaranteed non-null on a Page". Right conclusion, wrong mechanism — so it was worth reading the real chain instead of leaving a claim in a comment. Read from `dotnet/maui` at tags `9.0.111` and `10.0.130`, which agree in this area:

- `src/Controls/src/Core/BindableObject.cs` L22 / L28-29 / L34-38 — the base constructor does `_dispatcher = Dispatching.Dispatcher.GetForCurrentThread();` and the property is `public IDispatcher Dispatcher => _dispatcher ??= this.FindDispatcher();`. So a `MainPage` captures **the dispatcher of the thread it was constructed on**, before any handler exists. (`BindableObject.cs` starts with `#nullable disable`, so the property type is *oblivious* to the compiler: this call site can neither produce nor need a nullability warning.)
- `src/Controls/src/Core/DispatcherExtensions.cs` L11-47 (internal `FindDispatcher`) — the fallback order is (1) the element's `IMauiContext` → handler-services `IDispatcher`, (2) `Dispatcher.GetForCurrentThread()`, (3) for `Application` only, the `ApplicationDispatcher` service / its handler service, (4) `Application.Current?.Dispatcher`; if all of those miss it **throws** `InvalidOperationException("BindableObject was not instantiated on a thread with a dispatcher nor does the current application have a dispatcher.")`. It never returns `null`, so a wrong call site would surface as an exception, never as a `NullReferenceException`. Same file, same chain, same message at `10.0.130` (L11-47 there too).
- Android: `src/Core/src/Dispatching/DispatcherProvider.cs` (`s_dispatcherInstance` is `[ThreadStatic]`) + `src/Core/AndroidNative/maui/src/main/java/com/microsoft/maui/PlatformDispatcher.java` L14-19 — `PlatformDispatcher.create()` returns non-null **only when `Looper.myLooper() != null && Looper.myLooper() == Looper.getMainLooper()`**. MAUI startup (`MauiAppCompatActivity.OnCreate` → the `MauiApp` factory → `new App()` → `new MainPage()`) runs on the main looper, so step 2 of the chain succeeds and `_dispatcher` is a `Handler` on the main looper.
- **Timing parity, which is what the Part F UI check actually compares:** `src/Core/src/Dispatching/Dispatcher.Android.cs` L20-21 — `Dispatch` is `_dispatcher.Post(() => action())`, a plain `Handler.post`. The callback is therefore *always* enqueued and never run inline, even when the caller is already on the UI thread — the same shape as Xamarin.Forms' `Device.BeginInvokeOnMainThread`. The fetch still starts after the first layout pass, and the `await Task.Delay(100)` inside the lambda is carried over verbatim. `src/Core/src/Dispatching/Dispatcher.cs` L20-24 throws `ArgumentNullException` for a null action; ours is a lambda.

Consequences, all of them "do nothing": no Stage 5b work at this call site (`FindDispatcher` is unchanged at `10.0.130`, so the bump cannot turn it into a crash); no null-ref test for Part F; and do **not** "tidy" the kickoff into `OnAppearing` or a plain synchronous call — that changes when the first price fetch happens relative to the first layout pass, which is one of the things the Play build is compared against. The comment at L73-74 has been reworded to state the mechanism (constructor-captured thread dispatcher; `FindDispatcher` throws rather than returning null).

### H20 Alerts and `Application.MainPage`: which obsolete API is a MAUI 9 warning and which is a MAUI 10 rename (source read 2026-12-04)

Four `DisplayAlert` calls, one `MainPage` assignment and one more `MainPage` read are the last un-audited MAUI API surface in the shared code (`SahkoSpot\MainPage.xaml.cs` L99, L104, L355, L362; `SahkoSpot\App.xaml.cs` L18). The census was found by grepping the migrated tree rather than the plan: besides the two alert reads, `MainPage.xaml.cs` **L416** also reads `Application.Current.MainPage?.Width` as the fallback width for the Aurora chart (`chartContainer.Width > 0 && < 10000 ? chartContainer.Width : (Application.Current.MainPage?.Width ?? 360) - 70`), which makes it a Part F parity site as well as an obsolete-API site — if `Application.MainPage` ever returns a different page than `this`, the chart is drawn to the wrong width. Read at both tags:

| Member | MAUI 9.0.111 | MAUI 10.0.130 | Call sites |
|---|---|---|---|
| `Page.DisplayAlert(string,string,string)` / `(…,accept,cancel)` | present, **no** `[Obsolete]` (`Page.cs` L312, L318, L325, L340) | present but `[Obsolete("Use DisplayAlertAsync instead")]` (L361-379), and `DisplayAlertAsync` added (L382-403) | 4 |
| `Page.DisplayAlertAsync` | **does not exist** — grepping `Page.cs` at 9.0.111 for `DisplayAlert` returns only the four `DisplayAlert` overloads | present, non-obsolete | — |
| `Application.MainPage` getter | `[Obsolete("This property has been deprecated. For single-window applications, use Windows[0].Page…")]` (`Application.cs` L92-93), returns `Windows[0].Page` when a window exists | same | 3 (`MainPage.xaml.cs` L355, L362, **L416**) |
| `Application.MainPage` setter | `[Obsolete("This property is deprecated. Initialize your application by overriding Application.CreateWindow…")]` (L100-101) | same | 1 (`App.xaml.cs` L18) |
| `Application.Current` | `public static Application? Current { get; set; }` (L85) — **nullable** | same | 4 |

All four `Application.MainPage` sites are copied verbatim from the legacy file, which has them at `Sähköhinta App\Sähköhinta App\MainPage.xaml.cs` L341, L348 and L402; Xamarin.Forms 5 marks none of this obsolete, so the legacy build warns about nothing here.

So today, at MAUI 9, the expected CS0618 count from these sites is **4** (three `Application.Current.MainPage` reads + the `App.xaml.cs` write). There are **no nullability warnings anywhere in this project**, because `SahkoSpot.csproj` L29 sets `<Nullable>disable</Nullable>` (Stage 1, part of the "ported code predates nullable reference types" decision): `Application.Current` is still declared nullable in MAUI, but with NRTs off the compiler emits no `CS8602`, and `#nullable` is not re-enabled in any file. The null-deref at L355/L362 is therefore a theoretical runtime `NullReferenceException` only — `Application.Current` is never null while a page is running — not a build warning. `NoWarn`/`TreatWarningsAsErrors` are not set anywhere (`SahkoSpot.csproj` has neither, and there is no `Directory.Build.props`/`.targets` in `SahkoSpot\`, the repo root or any parent folder — verified by search), so the CS0618s are warnings, not build breaks. The 11 `Frame` sites and these 4 are the whole expected CS0618 list at Stage 5; the Part F warning census compares against it.

Why the code stays as it is until Stage 5b:

- **`DisplayAlert` → `DisplayAlertAsync` cannot be prepared early**, exactly like `SafeAreaEdges` (H11 §2): the new name does not exist at 9.0.111, so the rename must land **in the same commit as the TFM bump**. Add it to the Stage 5b step list next to the two `SafeAreaEdges="Container"` attributes.
- **`Application.Current.MainPage.DisplayAlert(…)` could become `this.DisplayAlert(…)` at MAUI 9 already** — `MainPage.xaml`'s root *is* the page assigned to `Application.MainPage` (`App.xaml.cs` L18), and nothing ever re-assigns it, so the receiver is the same object; the change would remove 3 of the 4 `Application.MainPage` CS0618s (L355, L362, L416) and the theoretical null-deref. **Not done now on purpose:** parity first, warnings second. Do it in Stage 5b together with the rename, and only if the on-device alert behaviour (the two "Anna numeroarvot kahden desimaalin tarkkuudella" paths, F27) and the Aurora chart width have been seen working through the current form.
- `MainPage = new MainPage();` in the `App` ctor is what the MAUI 9 *and* 10 templates still generate, and `Application.CreateWindow` is the eventual replacement; changing the app's root-page wiring is a Stage 7+ decision, not a migration step — it changes window creation order, which is one thing the Part F launch-parity check compares.

**Override (2026-12-19).** The user's "all of these gone" instruction lifted the deferrals in the three bullets above for the MAUI project: the `App.xaml.cs` write is now a `CreateWindow` override, the two alert reads are bare `DisplayAlert` calls, and the chart-width read is `this.Width` — all four `Application.MainPage` `CS0618`s are gone at MAUI 9, and the `stage-5b-bump.ps1` `DisplayAlert` pattern is now `await DisplayAlert(` × 4 (all four sites are bare awaits; the `.DisplayAlert(` pattern is gone with the prefixed calls). The `DisplayAlert` → `DisplayAlertAsync` rename itself is still 5b-only — `DisplayAlertAsync` does not exist at 9.0.111. The line numbers in this section (L99, L104, L355, L362, L416, App L18) are pre-cleanup. The launch-ordering caveat in the last bullet is now live: `CreateWindow` changed when the window is created, so the Part F launch-parity check is the gate that confirms nothing regressed (see the 2026-12-19 warning-cleanup bullet in the census, item (a)).

### H21 Stage 5 diffed back against the legacy tree, and the Stage 5b edits scripted (2026-12-05)

The static half of Part F is done: every migrated file was compared with its legacy original by `git diff --no-index --unified=1` (the point is *what changed*, not whitespace). Nothing undocumented was found, so any Part F failure is a MAUI **behaviour** difference, not a porting slip:

| File | Diff against the legacy original |
|---|---|
| `Platforms\Android\WidgetUpdateService.cs` | **empty — byte-identical.** The scheduler, `WidgetUpdateWorker` and `BootReceiver` came across untouched, so H18's unpinned-name problem is purely a build-side effect (assembly name → ACW name), not an edit |
| `Platforms\Android\NotificationHelper.cs` | the `Resource` alias line only |
| `Platforms\Android\PriceWidgetProvider.cs` | the `Resource` alias + the two `Preferences` → `SettingsStore` reads |
| `Platforms\Android\MainActivity.cs` | base class, the deleted `Forms.Init`/`Platform.Init`/`LoadApplication`, and `SetLocale()` moved before `base.OnCreate` (deliberate, Stage 3). The `[Activity]` attribute line, request code 1001, `RequestNotificationPermission`, `SetLocale`, and both scheduler calls are unchanged |
| `MainPage.xaml` | **the two `xmlns` lines only.** So `BarBackgroundColor`/`SelectedTabColor`/`CharacterSpacing`/`HasShadow`/`Style TargetType="Frame"`/the two `ListView`s are literally the legacy markup — Part F judges rendering, not markup |
| `Platforms\Android\Resources\layout\widget_layout.xml` | **empty — byte-identical**, which is what makes the `Resource.Id` check below meaningful rather than circular |
| `MainPage.xaml.cs` | only the documented Stage 2 (`SettingsStore`, `Dispatcher.Dispatch`) and Stage 5/F28 (`Rect`, `WithAlpha`) changes |
| `App.xaml` / `App.xaml.cs` | the xmlns line / the two `using` lines |
| `Services\PriceDataService.cs` | comment-only |

Numbers re-counted because the Part F warning census and the H14 deferral depend on them — **identical in both trees**: 11 `<Frame …>` elements, one `<Frame.Background>` property element (L151), one `Style TargetType="Frame"` (L89), 2 `<ListView>` elements, 2 `<ListView.…>` property elements.

Font parity (H13) is now closed statically: `MainPage.xaml` names exactly three families — `Inter` ×2, `SpaceGroteskSemiBold` ×8, `SpaceGroteskBold` ×7, the same counts as the legacy file — and `MauiProgram.ConfigureFonts` registers all six legacy aliases (`SpaceGrotesk`, `SpaceGroteskSemiBold`, `SpaceGroteskBold`, `Inter`, `InterSemiBold`, `InterBold`), matching the six `.ttf` files in `SahkoSpot\Resources\Fonts\`. An `Unable to load font` line at runtime would therefore point at the `<MauiFont Include="Resources\Fonts\**" />` glob or the file bytes, never at a missing alias.

Native TLS (Stage 3 note in `PriceDataService`) re-verified in the installed pack: `Microsoft.Android.Sdk.Windows\35.0.78\targets\Microsoft.Android.Sdk.DefaultProperties.targets` L10 defaults `AndroidHttpClientHandlerType` to `Xamarin.Android.Net.AndroidMessageHandler` and L115 sets `UseNativeHttpHandler=true`, so `new HttpClient()` keeps Android's TLS stack with no csproj property.

Identity pins re-read from the tree (nothing had drifted): `ApplicationId com.companyname.s_hk_hinta_app`, `ApplicationVersion 2`, `ApplicationDisplayVersion 1.1`, `SupportedOSPlatformVersion 31.0`, `TargetPlatformVersion 35.0`, `AndroidResgenNamespace Sahkonhinta_App.Droid`; the four `uses-permission` lines and `<application android:label="SähköSpot.Android" android:theme="@style/MainTheme" />`; `[BroadcastReceiver(… Name="com.sahkonhinta.widget.PriceWidgetProvider")]` + `[MetaData("android.appwidget.provider", Resource="@xml/widget_info")]`, and `xml\widget_info.xml` identical to the legacy copy. One expected difference for Part F probe 1: the legacy manifest said `android:targetSdkVersion="34"`, so the merged manifest should read **35** — that number moving is correct, everything else in probe 1 moving is not.

Toolchain re-checked as CLAUDE.md asks after any VS update: still `.NET SDK 9.0.321`, workload manifests stop at band `9.0.100` (no 10 band), Android platforms 31–35, build-tools 32.0.0 + 35.0.0. Stage 5b stays blocked on the developer's VS Installer + `sdkmanager` work.

**Working-tree warning (hit on 2026-12-05).** While committing this stage, `part-f-checks.ps1` was found reverted to its `af6e40a` content: the uncommitted probes that had been added to it during the previous session (the expected-warning block and the merged-manifest expectations) had vanished, and `git status` no longer reported the file as modified. Nothing else in the tree had drifted, and there is no commit or reflog entry for it, so the likely cause is an external "discard/undo" (an IDE revert or `git checkout -- .`) rather than anything in this plan. The two blocks were re-applied in the next commit. Practical consequence: **commit stage work as soon as it is written**, and if a file looks shorter than expected, compare it with `git show HEAD:<path>` before re-editing.

**The two new scripts.** `stage-5b-bump.ps1` applies the Stage 5b step-2 mechanical edits — literal-text replacements across `SahkoSpot.csproj`, `MainPage.xaml` and `MainPage.xaml.cs` — with occurrence-count guards (a pattern that is missing or appears an unexpected number of times aborts the whole run with **nothing written**), BOM and line-ending preservation, and `-DryRun`. `stage-5b-bump-test.ps1` runs it against throwaway copies in `%TEMP%\opencode\stage5b-test` and asserts the result; it never touches the repo files, and it is worth re-running after any hand edit of those three files. Run 2026-12-05: 8/8 edits proposed, second run correctly refuses (`pattern occurred 0 time(s), expected 1`), 12/12 assertions pass, and the encoding table shows `MainPage.xaml.cs` keeping its UTF-8 BOM + 666 CRLFs, `MainPage.xaml` keeping CRLF without BOM and `SahkoSpot.csproj` keeping LF without BOM, with no line-count change in any file. Run 2026-12-19 (after the warning cleanup re-shaped the call sites): **9** edits proposed — the `DisplayAlert` rename is now one `await DisplayAlert(` × 4 pattern (H20 override) and a new edit moves the `Lifecycle.Service` pin 2.8.7.3 → 2.11.0.1 in lockstep with `Work.Runtime` 2.12.0 (nuspec-verified floor; leaving the old pin would be `NU1605`) — second run correctly refuses, **14/14** assertions pass, and the encoding table shows `MainPage.xaml.cs` keeping its UTF-8 BOM + 683 CRLFs, `MainPage.xaml` keeping CRLF without BOM and `SahkoSpot.csproj` keeping LF without BOM, with no line-count change in any file. The old "neither script touches `Application.Current.MainPage`" sentence is obsolete: those reads were removed on 2026-12-19 (H20 override), and the test now asserts their absence.

### H22 🔎 Two layout defaults moved between Xamarin.Forms and MAUI 9, so "the XAML is verbatim" does not mean "the page looks the same"

Stage 2's note in Part C read *"the XAML is copied verbatim; no attribute mapping is needed"*. True of the
**file** (H12: a 2-line diff), false of the **rendering**, because two defaults changed underneath it. Source
read at Xamarin.Forms `5.0.0` and MAUI `9.0.111`:

| Default | Xamarin.Forms 5.0.0 | .NET MAUI 9.0.111 |
|---|---|---|
| `Grid.RowSpacing` / `Grid.ColumnSpacing` | `6d` — `Xamarin.Forms.Core/Grid.cs` L20, L23 (`BindableProperty.Create` with that default) | `0d` — `src/Controls/src/Core/Layout/Grid.cs` L38, L42 (`…CreateProperty(0d)`) |
| `StackLayout.Spacing` | `6d` — `Xamarin.Forms.Core/StackLayout.cs` L12 (`static readonly BindableProperty CreatingSpacing = new(6d)`) | `0d` — `src/Controls/src/Core/Layout/StackBase.cs` L7 (`BindableProperty.Create(nameof(Spacing), typeof(double), typeof(Layout), default(double), …)` — no default ⇒ `0`). MAUI's `Microsoft.Maui.Controls.StackLayout` derives from `StackBase`; only the never-referenced `Microsoft.Maui.Controls.Compatibility.StackLayout` keeps 6. |

Checked and **not** changed, so the list is complete for the elements this page actually uses: `Frame.HasShadow`
(`true` in both), `Frame.CornerRadius` (`-1` ⇒ 0 in both, and `CardStyle` pins 22 anyway), `Label.LineBreakMode`
(`WordWrap` in both), `CharacterSpacing` (both multiply by `0.0624f` — XF `Extensions.cs` L46 vs MAUI
`src/Core/src/Platform/Android/UnitExtensions.cs` L6-L10 — and both label renderers pass `CharacterSpacing.ToEm()`).
`BoxView` has no spacing property, and both frameworks measure `ListView`/`ViewCell` rows. `RowDefinition.Height`
and `ColumnDefinition.Width` defaults are also a known drift area between the two frameworks, but moot in this
file: all 22 definitions in `MainPage.xaml` (15 `ColumnDefinition`, 7 `RowDefinition`, L176-L377) state
`Height=`/`Width=` explicitly, none is a bare `<RowDefinition/>`.

Also not a silent risk: `TabbedPage`'s cross-platform `ToolbarPlacement` (MAUI's `TabbedPage` has no such
property at all — only the Android-specific attached one F4 found, so the attribute either works or fails to
compile, it cannot drift), and `IsTabStop`/`TabIndex` (absent in MAUI ⇒ hard XAML error; unused here anyway).

**Where it bites in `MainPage.xaml`** (line numbers are the MAUI copy after the fix below; the legacy file has the
same markup at its own numbers). Everything else already states its spacing — the two Aurora roots say
`Spacing="0"`, the content grids say `RowSpacing="10"` and/or `ColumnSpacing="10"`, the small stacks say
`Spacing="15/10/8/6/5/4/2/1"`, and the L195 grid even pins `ColumnSpacing="0"` explicitly, which shows the 2022
author knew the default was 6 and overrode it where it mattered. Five containers were left at the framework default:

| Site | What it is | Legacy | MAUI 9 if left alone |
|---|---|---|---|
| `Grid` L174 (2 `*` columns, no `RowDefinitions`) | the "KESKIHINTA TÄNÄÄN / HUOMENNA" average pair inside the Aurora card | 6pt between the columns | 0 — the two average blocks touch |
| **`Grid` L291 and L313** (2 columns, inside the two `ListView` `ViewCell`s) | every price row: `klo HH:mm` + `0.00 c/kWh` | 6pt | 0 — **the most visible one**: each row's time and price labels sit flush, on every row of both lists |
| `Grid` L374 (`*` + `Auto`) | the ASETUKSET spot-provision row: the `Entry` and its `c/kWh` suffix | 6pt | 0 — the unit label touches the input box |
| **`StackLayout` L281** (3 children, inside `priceListFrame`) | the `HINNAT TÄNÄÄN` eyebrow, the divider `BoxView`, the `ListView` | 6pt above and below the divider | 0 — the header block tightens against the divider and the list |
| `StackLayout` L248, L340, L387 | one direct child each | 0 | 0 — no observable change, left alone |

**Applied in the same commit as this entry:** the legacy values are now pinned in the XAML —
`ColumnSpacing="6"` at L174, L291, L313, L374 and `Spacing="6"` at L281 — with a comment above the average-price
`Frame` saying why, so nobody "cleans up" an attribute that looks redundant. That keeps the on-device comparison
apples-to-apples, and the opposite choice — adopt the tighter MAUI spacing, which arguably suits the 2026 Aurora
design — stays a single revert of those five attributes. Comparing the MAUI build against the phone's Play build
and writing the differences off as "MAUI did that" would waste the only real regression net this migration has: a
genuine Stage 2-5 slip would hide among expected drift.

For Part F probe 6: the HINNAT and ASETUKSET pages should match the Play build **including** these gaps. If a
price row, the average pair, the price-list header or the spot-provision row is off by ~6pt,
`git diff master -- SahkoSpot/MainPage.xaml` should be the first thing you read — a missing
`Spacing`/`RowSpacing`/`ColumnSpacing` beats any renderer theory.

**Re-verified after the pins:** `stage-5b-bump-test.ps1` was re-run against the edited `MainPage.xaml` and still
applies all 8 edits with 12/12 assertions passing (the `SafeAreaEdges` patterns anchor on the `<ContentPage
Title=…>` prefix, which the pins do not touch), and the encoding table still shows CRLF-without-BOM for the XAML.
The script's own log label for the ASETUKSET page was corrected from L332 to L335.

### H23 On-device parity confirmed, `Frame`→`Border` done, decimal policy set (2026-12-10)

The first build to reach Android packaging did so after the repo was moved out of the non-ASCII outer folder
(`C:\Users\ronie\Documents\Repos\Sähköspot` → `C:\Repos\SahkoSpot`): `aapt2` cannot resolve a non-ASCII `-A`
assets path (APT2264 here, APT2265 on newer SDKs; dotnet/android#6925, closed 2026-12-07 as not planned — the
underlying bug is parked at Google's tracker and is **not** fixed by any SDK on this machine). The inner
`SahkoSpot` folder was ASCII on purpose for exactly this class of failure; the outer folder was the last
non-ASCII component. **Any future clone must live on an ASCII path, outer folder included.**

With packaging working, the developer ran the MAUI build on a pixel_7 emulator and confirmed the app renders and
fetches prices — that is the on-device parity check H14 gated the conversions on, so this commit does them:

- **All 11 `Frame` sites → `Border`**, XAML-only per the H14 mapping (the three code-behind-touched members —
  `chartFrame.IsVisible`, the two `priceListView*` — exist on `Border` unchanged). `BorderColor` → `Stroke`
  (new `CardBorderBrush` resource for the `{StaticResource CardBorderColor}` uses; inline `SolidColorBrush` for
  the literals), `CornerRadius` → `StrokeShape`/`RoundRectangle` (new `xmlns:shapes`), `HasShadow="False"`
  dropped — every `Frame` here already had it `False` and `Border` carries no default shadow, so nothing
  renders differently. `BackgroundColor`/`Padding`/`Margin`/`x:Name`/`IsVisible` are inherited from
  `VisualElement`/`View` and stay verbatim (metadata-verified at 9.0.111: `BackgroundColor` and `Background`
  are `VisualElement` properties; `BorderColor`/`CornerRadius`/`HasShadow` are `Frame`-only). `CardStyle` is
  retargeted `TargetType="Border"` with its `Stroke`/`StrokeShape` setters; a `Style` with the wrong `TargetType`
  is a runtime exception, so that retarget is part of the conversion, not an extra.
- **The 2 `ListView`s stay.** They carry no obsolete attribute at 9.0.111 and only gain one at 10.0.130 (H14);
  the `CollectionView` conversion still waits for Stage 5b+.
- **Deprecated StackLayout expansion options removed (4 × CS0618):** `FillAndExpand` → `Fill` on the chart
  `AbsoluteLayout` and both `ListView`s, `EndAndExpand` dropped from the ASETUKSET footer `StackLayout`. All
  four sit inside a vertical `StackLayout` inside a `ScrollView`, where the `Expand` part is a no-op (the
  scroll view hands them their natural height), so `Fill`/nothing is the same rendering without the warning.
- **Decimal policy:** every price now renders exactly two decimals — `:F2` on the hero and the six card
  labels, `0.00` in the list-row `StringFormat` and in both chart label kinds (bar labels and y-axis ticks),
  and the widget/notification were already `F2`. The tax percent renders one decimal (`:F1` on `taxLabel`,
  matching the existing "25,5%" preset button); the spot-provision it mentions is a price and takes `F2`.
  Chart bar labels widened from `barWidth` to the whole slot (the bar is slot-centred) so the fourth digit is
  not clipped.

Expected warning state after this commit — **corrected 2026-12-10, see H24**: this paragraph
originally claimed the new project would keep *exactly one* visible warning (the deliberate
`NU1608`), which undercounted: it only counted the sites the Frame/AndExpand/decimal work
touched. The actual build of `c0e2cf1` also emitted the four `Application.MainPage` CS0618s
(which H20 already documented as warning at MAUI 9 — the original sentence contradicted H20),
six compiled-binding hints, one CS4014, seven `Color.FromHex` CS0618s and two CA1416s. The
`NU1608` (`Xamarin.AndroidX.Work.Runtime` → `Lifecycle.Runtime` 2.8.7.3) stays visible on
purpose — pinning it risks a runtime `MissingMethodException`. The `Microsoft.CSharp` conflict
and the legacy NU1608/CS4014 belong to the **legacy** projects and stay untouched (ground
rule 6). H24 records the full census and the cleanup that removes every new-project warning
except the NU1608. `ListView` CS0618s still arrive with Stage 5b as H11 predicts.

### H24 The real warning census after `c0e2cf1`, and the cleanup that empties the new project (2026-12-10)

The developer built the pushed `c0e2cf1` on the **second machine** — the `C:\Repos\SahkoSpot`
checkout in the build log is that machine's, which is why `C:\Repos` does not exist on the
agent's machine (H23's "the repo was moved" narrative was a copy to the other machine, not a
move of this one). That build is the first *complete* warning list for the new project; it is
censused here and cleaned up in the commit that follows this entry.

| Warning (MAUI 9.0.111, `net9.0-android35.0`) | Count | Site(s) | Resolution |
|---|---|---|---|
| CS0618 `Application.MainPage` **set** | 1 | `App.xaml.cs` ctor | **fixed** — `CreateWindow` override (below) |
| CS0618 `Application.MainPage` **get** | 3 | `MainPage.xaml.cs` the two `DisplayAlert` calls + the chart-width fallback (H20's three reads) | **fixed** — `this.DisplayAlert` ×2, `this.Width` |
| "Binding could be compiled…" (XamlC) | 6 | the three bindings × the two `DataTemplate`s in `MainPage.xaml` | **fixed** — named `PriceRow` type + `x:DataType` |
| CS4014 un-awaited call | 2 | `MainPage.xaml.cs` `FetchJsonDataAsync(forceRefresh: true);` **+ legacy** `Sähköhinta App\MainPage.xaml.cs` L280 (same pattern — the MAUI code was ported from it) | SahkoSpot **fixed** with a `_ =` discard; legacy **untouched** (rule 6) |
| CS0618 `Color.FromHex(string)` | 7 | the chart colours in `MainPage.xaml.cs` | **fixed** — `Color.FromArgb(string)` |
| CA1416 `Manifest.Permission.PostNotifications` | 2 | `MainActivity.cs` `CheckSelfPermission`/`RequestPermissions` calls | **fixed** — `OperatingSystem.IsAndroidVersionAtLeast(33)` guard (the first attempt passed the enum and hit CS1503 — see the addendum below) |
| NU1608 Lifecycle | 1 | Work.Runtime → Lifecycle.Runtime 2.8.7.3 | **kept** (deliberate, H23) |
| `Microsoft.CSharp` 2.0.5.0-vs-4.0.0.0 conflict | — | legacy projects | **untouched** (rule 6) |

Facts verified before writing code (9.0.111 offline package metadata, `System.Reflection.Metadata`):

- `Color.FromArgb(string)` exists with a **byte-identical signature** to `Color.FromHex(string)`
  (`00 01 12 2C 0E` — static, one string param, returns `Color`): a drop-in rename, exactly
  what the obsolete message prescribes ("Use FromArgb instead").
- `IDispatcher.Dispatch` returns **void** (`Microsoft.Maui.Dispatching.IDispatcher` in
  `Microsoft.Maui.dll`), so `Dispatcher.Dispatch(async () => …)` in the page ctor binds to
  `Action` (async void) and is **not** a CS4014 site. The two CS4014s are the two
  `FetchJsonDataAsync(forceRefresh: true);` statement calls, one per tree.
- `Application.CreateWindow` is `Window CreateWindow(IActivationState)` (instance, one param):
  the `App.xaml.cs` override matches. `IActivationState` is **`Microsoft.Maui`** — assembly
  metadata of `Microsoft.Maui.dll` at 9.0.111 (the source file agrees:
  `src/Core/src/IActivationState.cs` declares `namespace Microsoft.Maui`); an earlier draft of
  this entry guessed `Microsoft.Maui.Hosting`, which the metadata refutes, and the explicit
  `using Microsoft.Maui.Hosting;` it motivated was dropped again before the commit. No using
  is needed at all: `Microsoft.Maui` heads the 18-item global-usings list of
  `Microsoft.Maui.Controls.Globs.props` (L191 above, re-verified against the 9.0.111 source),
  and the set is demonstrably live in this project — the `c0e2cf1` build compiled
  `Color`/`TabbedPage`/`Preferences` with no explicit usings. `Microsoft.Maui.Layouts` is not
  in the list, which is exactly the CLAUDE.md gotcha behind the explicit import in
  `MainPage.xaml.cs`.
- The override is written **without** a `?` on `IActivationState`, although the base virtual
  (`Application.cs` L531 at the `9.0.111` tag) and the `maui-mobile` template at **both**
  9.0.111 and 10.0.130 annotate the parameter `IActivationState?`: this project compiles with
  `<Nullable>disable</Nullable>` (csproj, Stage 1 decision), where annotations take no part in
  signature matching — and writing `?` in source there would itself emit CS8632. Do not
  "align with the template" by adding it back.
- The CS4014 fix uses a `_ =` discard rather than making `reloadButton_Clicked`
  `async void` + `await`: the discard preserves the legacy fire-and-forget semantics exactly
  (an async-void handler would turn any unobserved `FetchJsonDataAsync` fault — caught inside
  anyway — into a sync-context crash).
- The boot path was verified against the 9.0.111 **sources** (blobless clone at tag `5531aa9`),
  not just trusted from the obsolete message: Android runs `MauiAppCompatActivity.OnCreate` →
  `CreatePlatformWindow` (`src/Core/src/Platform/Android/ApplicationExtensions.cs` L46) →
  `IApplication.CreateWindow` → the explicit implementation (`Application.cs` L428) → the
  virtual `CreateWindow(activationState)` (L448) → the `App.xaml.cs` override, whose window is
  added to `Windows` (L455-456) before the activity binds it. Consequences: (a) the `MainPage`
  getter (L95-98: `Windows[0].Page` whenever `Windows.Count > 0`) resolves to the very instance
  the old setter produced — the premise of both the `App.xaml.cs` comment and the
  `MainPage.xaml.cs` receiver swaps; (b) the `InvalidOperationException` at L450-451 ("Both
  MainPage was set and CreateWindow was overridden") cannot fire because nothing sets `MainPage`
  any more, `MauiProgram.cs` included; (c) H20's "changes window creation order" parity caveat
  does not materialise at 9.0.111 — even the base virtual's fallback (L546-547) built
  `new Window(_singleWindowMainPage)` from that same single `CreatePlatformWindow` call site,
  so old and new create the window at the same point in the same order; (d) the `IWindowCreator`
  DI consult (L533-536) sits inside the base virtual's own body, which the override replaces, so
  it never runs in this app with or without a registration — and 9.0.111 ships no default
  registration (the scoped grep over `src/Core` + `src/Controls/src/Core` found only the
  interface definition, the consult itself and PublicAPI entries; a whole-repo
  registration-pattern grep over `*.cs` at the tag adds only two unit-test mocks of the service
  container in `ApplicationTests.cs` L210/L229 — nothing in production code registers it), so
  the old setter path — which did go through the base
  virtual — behaved identically. Re-confirmed by reading `Application.cs` directly in the
  9.0.111 clone (L428-459 explicit impl, L531-552 base virtual).

The three `Application.MainPage` reads implement H20's own deferred step early (H20: "could
become `this.DisplayAlert(…)` at MAUI 9 already … Not done now on purpose: parity first,
warnings second"): parity was confirmed on the emulator the same day and the developer asked
for the warnings gone. The receiver-identity argument is H20's, unchanged — the page *is*
`Application.MainPage`, nothing reassigns it, and after the `CreateWindow` switch the getter
still resolves to the same instance via `Windows[0].Page`. The width fallback's `?? 360`
branch only fired when `MainPage` was null, impossible inside an instance method of the page,
so the reachable behaviour is identical (the `chartWidth <= 0` guard below it still catches
the un-laid-out `-1` case exactly as before). The `DisplayAlert` → `DisplayAlertAsync` rename
still waits for Stage 5b — the new name does not exist at 9.0.111 (H20 table).

The six binding warnings needed a named row type because `x:DataType` cannot reference an
anonymous type: `PriceRow` (`SahkoSpot/PriceRow.cs`) keeps the old anonymous type's exact
property names (`date`/`value`/`color`, lowercase like the sibling `Price` class), so the XAML
bindings and the `dynamic` `DrawChart` path needed no changes at all. Compiled bindings are
case-sensitive; the names match the `{Binding date}`/`{Binding value}`/`{Binding color}`
usages verbatim.

Expected state after the cleanup commit: **SahkoSpot emits exactly one warning — the
deliberate NU1608.** The legacy projects keep their pre-existing noise (the `Microsoft.CSharp`
conflict, its NU1608(s), one CS4014) until Stage 7 removes them.

**H24 addendum (2026-12-10, second round) — the `fb2196e` build.** The report is consistent
with one whole-solution build **on this machine**: the `Microsoft.CSharp` conflict text names
`C:\Users\ronie\Documents\Repos\Sähköspot\...`, the iOS-side conflict shows all four solution
projects were built, and the CS1503 below can only come from SahkoSpot (the legacy tree has no
`IsAndroidVersionAtLeast` anywhere), so its C# compile ran here too (the `c0e2cf1` census
above was the *second* machine's). Outcome: every fix except the CA1416 guard compiled clean
— the report contains none of the CS0618s, binding hints or the SahkoSpot CS4014 — and the
guard introduced **one new error of mine**: it was written
`OperatingSystem.IsAndroidVersionAtLeast(BuildVersionCodes.Tiramisu)`, but the .NET 9 guard's
parameter is `int` and an enum constant does not convert implicitly (CS1503 "cannot convert
from 'Android.OS.BuildVersionCodes' to 'int'"). Fixed with the int literal `33` — the form the
CA1416 docs and the MAUI sources themselves use (`IsAndroidVersionAtLeast(24)`/`(29)`), so
analyzer recognition is not in doubt. A `(int)BuildVersionCodes.Tiramisu` cast would compile
too, but whether the analyzer constant-folds a conversion argument was **not** verified, and
an unverified guard form is exactly how the first attempt went wrong; the no-CA1416 absence in
the `fb2196e` report proves nothing while the guard call itself fails to compile.

Everything else in the report is the expected remainder, each item attributed:

- **SahkoSpot NU1608 (Lifecycle)** — the deliberate one, mechanism now pinned down:
  `Xamarin.AndroidX.Work.Runtime 2.9.0`'s own nuspec depends on `Lifecycle.Service 2.6.2.3`
  (constraint `Runtime [2.6.2.3, 2.6.3)`) while its sibling dependencies pull
  `Lifecycle.Runtime 2.8.7.3` — a package-internal inconsistency (SahkoSpot
  `obj/project.assets.json`, `Work.Runtime/2.9.0` block). The legacy tree escapes this NU1608
  only because its *direct* `Lifecycle.Runtime 2.6.2.3` pin satisfies the constraint. Still
  kept visible on purpose (pinning 2.8.7.3 down risks a runtime `MissingMethodException`);
  `<NoWarn>NU1608</NoWarn>` remains a one-line option if the developer ever wants the build
  fully silent.
- **CS4014 ×1** — the legacy twin at `Sähköhinta App\MainPage.xaml.cs` L280; a
  statement-level `…Async(` grep over SahkoSpot comes back empty, so the `_ =` fix there
  holds. Rule 6, Stage 7.
- **`Microsoft.CSharp` conflicts ×2** — legacy: the shared netstandard2.0 output (4.0.0.0)
  vs the MonoAndroid v1.0 and **Xamarin.iOS v1.0** reference assemblies (2.0.5.0, "chosen
  because it was primary"). The iOS-side conflict appears because the solution
  (`Sähköhinta App.sln`) carries all four projects; iOS is out of scope. Rule 6.
- **Xamarin.Forms NU1608 ×2** — legacy Android csproj's *own* direct pins against
  Xamarin.Forms 5.0.0.2515's bounds: `Xamarin.AndroidX.Core 1.12.0.3` (XF wants
  `>= 1.6.0.1 && <= 1.7.0.2`) and `Lifecycle.LiveData 2.6.2.3` (XF wants `< 2.4.0`). These
  are the rule-6 AndroidX pins; untouched until Stage 7.

Machine note for future rounds: SahkoSpot's C# compile runs fine **here** (the CS1503 above
was produced on this machine), but APK packaging still dies at aapt2 with APT2264/2265 on the
`ä` in the workspace path (H23) — the installable APK still has to come from the ASCII clone.

**Superseded 2026-12-19** (kept as written, for the record): the `NU1608` above was fixed by the `Lifecycle.Service` 2.8.7.3 pin (build-outcome census, 2026-12-19 bullet, item (e)), the `Application.MainPage` `CS0618`s were fixed the same day (item (a)), and the four legacy lines — the `Microsoft.CSharp` `MSB3277` and the two Xamarin.Forms-constraint `NU1608`s included — were fixed under the user-approved exception (item (f)). A full-solution build now expects **zero warnings**; only the `ListView` `CS0618`s remain, as Stage 5b arrivals.

### H25 The two-machine merge `db98a95`, and the resolution of its four marker files (2026-12-19)

The 2026-12-19 warning cleanup ran twice in parallel: this checkout's line (`dfb6f2d`…`3272581`, recorded in the census bullet above) and the second machine's line (`fb2196e`…`8d7c980`, recorded in H24). Both branched from `c0e2cf1` and both reached `origin/maui-migration`; the merge `db98a95` ("resolved conflicts") committed the four `.cs` files **with their conflict markers still inside** — the twelve CS8300 "Merge conflict marker encountered" errors (three per file: `App.xaml.cs`, `MainPage.xaml.cs`, `Platforms\Android\MainActivity.cs`, `PriceRow.cs`) that the next build reported.

Resolution (this commit): markers removed by keeping **this checkout's implementation** in all four files. Reasons: (a) the merge had already auto-resolved the surrounding lines to it — the `reloadButton_Clicked` signature is `async void` (only this line changed that line, so git took it), and H24's `_ =` discard body under that signature would contradict its own comment ("the handler … cannot await"); (b) it is the form this machine's zero-warning build verified; (c) the census items (a)-(e) above describe it. The two implementations are semantically identical at every site:

| Site | Kept (this checkout) | Dropped (H24's line) | Behaviour |
|---|---|---|---|
| `App.xaml.cs` | expression-bodied `CreateWindow => new Window(new MainPage())` | block-bodied `{ return …; }` | identical — same wiring H24's boot-path verification covers |
| `MainPage.xaml.cs` reload | `async void` + `await FetchJsonDataAsync(…)` | `void` + `_ = FetchJsonDataAsync(…)` | identical in practice — `FetchJsonDataAsync` catches everything, so neither form leaks a fault to the sync context (H24's own argument concedes this); the awaited form matches the merged `async void` signature |
| `MainActivity.cs` CA1416 | `if (OperatingSystem.IsAndroidVersionAtLeast(33)) { …request… }` | `if (!…AtLeast(33)) return;` then request | identical — both gate the same two calls on API 33+ with the int literal 33 (the form H24's addendum settled on after CS1503) |
| `PriceRow.cs` | compact comment | longer comment, blank lines between properties | identical type: `date`/`value`/`color`, same names, same case |

The only non-marker residue the merge brought into these files: H24's line's extended chart-width fallback comment in `MainPage.xaml.cs` (auto-merged, comment-only; the code line under it is this line's `this.Width - 70`) — kept as-is, it documents the receiver swap more fully than the one-liner it extends. After the resolution, `App.xaml.cs`, `MainActivity.cs` and `PriceRow.cs` are byte-identical to `3272581`, and `MainPage.xaml.cs` differs from it only by that comment.

Two H24 statements no longer describe the merged tree and are superseded by this line's later commits: "SahkoSpot emits exactly one warning — the deliberate NU1608" and the addendum's NU1608 "still kept visible on purpose" — the `Lifecycle.Service` 2.8.7.3 pin (census item (e)) removed that NU1608, and the legacy lines were cleared under the user-approved exception (item (f)). The merged tree therefore builds with **zero warnings**; H24's census table, verification evidence and the CS1503 addendum all remain accurate as the record of the second machine's round.

