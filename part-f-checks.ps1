<#
.SYNOPSIS
    Part F device checks for the SähköSpot MAUI migration - read-only by default.

.DESCRIPTION
    Implements the probes listed in IMPLEMENTATION.md -> Part F (and the Stage 5b settings
    continuity test in H11). It only reads from the device unless you pass -Trigger.

    Run it from the repository root with the phone attached and USB debugging enabled:

        .\part-f-checks.ps1                      # every read-only probe
        .\part-f-checks.ps1 -Snapshot            # also save the two prefs files locally
        .\part-f-checks.ps1 -CompareSnapshot     # diff saved prefs against the device (Stage 5b test)
        .\part-f-checks.ps1 -Trigger             # ALSO sends the widget-update broadcast (writes)
        .\part-f-checks.ps1 -Apk <path>          # merged-manifest dump of a specific APK

    Nothing here uninstalls anything, clears app data, or writes to the device except the
    documented APPWIDGET_UPDATE broadcast. See H11: never "clear data" / uninstall between
    the Xamarin and MAUI installs, that is what wipes the settings the test is about.

.NOTES
    Needs: adb (Android SDK platform-tools) and aapt (build-tools, version must match the
    TFM band - 35.0.0 for net9.0-android35.0). Run-as only works on a Debuggable build.
#>
[CmdletBinding()]
param(
    [string]$Apk = '',
    [string]$Package = 'com.companyname.s_hk_hinta_app',
    [string]$Adb = '',
    [string]$Aapt = '',
    [switch]$Trigger,
    [switch]$Snapshot,
    [switch]$CompareSnapshot
)

$ErrorActionPreference = 'Continue'
$WidgetReceiver = 'com.sahkonhinta.widget.PriceWidgetProvider'
$WidgetPrefs    = 'SahkoHintaWidgetPrefs'
$SettingsPrefs  = $Package + '_preferences'   # default SharedPreferences file, minus .xml
$SnapshotDir    = Join-Path $env:TEMP 'sahkospot-partf'

function Write-Head([string]$text) {
    Write-Host ''
    Write-Host ('=' * 78) -ForegroundColor DarkGray
    Write-Host $text -ForegroundColor Cyan
    Write-Host ('=' * 78) -ForegroundColor DarkGray
}

function Invoke-Adb([string[]]$adbg) {
    # adb prints most of its diagnostics on stderr; merge so the report reads top to bottom.
    # `adb logcat` etc. block forever when no device is attached, so stop asking once probe 0
    # has established that the phone is not there. Explicitly $false only - unset means "try".
    if ($script:HasDevice -eq $false) { return }
    & $adb @adbg 2>&1 | ForEach-Object { $_.ToString() }
}

function Ensure-AdbServer {
    # Start the adb daemon *detached* before anything else talks to adb. If the first adb call in this
    # script has to cold-start the daemon, the daemon outlives that call and keeps whatever handles it
    # inherited - and every PowerShell redirection/pipe goes through a handle. The reader then never
    # sees EOF: the script prints its whole report and the calling process still sits there hours later
    # (killing the adb.exe releases it, which is how this was confirmed on 2026-12-05). A detached
    # Start-Process without redirection gives the child a fresh window instead of our handles, so the
    # daemon inherits nothing. Do NOT add -Wait (hangs on adb) and do NOT add -RedirectStandardOutput
    # (that alone makes Start-Process inherit the parent's handles and the hang comes back). Measured:
    # returns in 0.06 s here, the piped probes then run in ~2 s.
    Start-Process -FilePath $adb -ArgumentList 'start-server' -WindowStyle Hidden
    Start-Sleep -Milliseconds 900
}

function Skip-NoDevice {
    Write-Host '  skipped: no phone attached (attach it and re-run this script).' -ForegroundColor Yellow
}

function Get-AdbDevices {
    # Same handle problem as Ensure-AdbServer, but for the probe that needs the output: if the
    # daemon happens to (re)start here, it inherits this PowerShell pipeline and the pipeline never
    # closes. Let the client write to files and read them back instead of piping.
    $o = Join-Path ([System.IO.Path]::GetTempPath()) 'sahko-adb-devices-out.txt'
    $e = Join-Path ([System.IO.Path]::GetTempPath()) 'sahko-adb-devices-err.txt'
    Start-Process -FilePath $adb -ArgumentList 'devices', '-l' -NoNewWindow -Wait -RedirectStandardOutput $o -RedirectStandardError $e
    Get-Content -Path $o -ErrorAction SilentlyContinue
    Get-Content -Path $e -ErrorAction SilentlyContinue
}

function Find-Tool([string]$name, [string]$override) {
    if ($override) { if (Test-Path $override) { return (Resolve-Path $override).Path } }
    $cmd = Get-Command $name -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    # Fall back to the default VS/Android SDK locations.
    $root = "${env:ProgramFiles(x86)}\Android\android-sdk"
    if ($name -eq 'adb') { $cand = Join-Path $root 'platform-tools\adb.exe' }
    else {
        $bt = Get-ChildItem (Join-Path $root 'build-tools') -Directory -ErrorAction SilentlyContinue |
              Sort-Object Name -Descending | Select-Object -First 1
        $cand = if ($bt) { Join-Path $bt.FullName 'aapt.exe' } else { $null }
    }
    if ($cand -and (Test-Path $cand)) { return $cand }
    return $null
}

# Static, repo-side, runs with no phone attached. Guards the H22 pins: MAUI defaults
# Grid.ColumnSpacing and StackLayout.Spacing to 0 where Xamarin.Forms used 6, so the migrated
# page states those five values explicitly. If they go missing (a "cleanup" edit, a re-merge) the
# on-device comparison in probe 6 silently starts comparing different layouts.
Write-Head 'S. Repo-side: the H22 spacing pins in SahkoSpot\MainPage.xaml'
$xaml = Join-Path $PSScriptRoot 'SahkoSpot\MainPage.xaml'
if (Test-Path -LiteralPath $xaml) {
    $lines = Get-Content -LiteralPath $xaml
    $pins = @()
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -match 'ColumnSpacing="6"' -or $lines[$i] -match '<StackLayout Spacing="6">') {
            $pins += ('  L{0}: {1}' -f ($i + 1), $lines[$i].Trim())
        }
    }
    $pins | ForEach-Object { Write-Host $_ }
    if ($pins.Count -eq 5) {
        Write-Host '  OK: 5 pinned containers (4 Grid.ColumnSpacing + 1 StackLayout.Spacing)' -ForegroundColor Green
    } else {
        Write-Host "  CHECK: expected 5 pinned lines (H22), found $($pins.Count) - IMPLEMENTATION.md H22 lists the sites" -ForegroundColor Yellow
    }
    $anchor = -1
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -match 'x:Name="priceListFrame"') { $anchor = $i; break }
    }
    if ($anchor -ge 0 -and ($anchor + 1) -lt $lines.Count -and $lines[$anchor + 1] -match '<StackLayout Spacing="6">') {
        Write-Host '  OK: the price-list StackLayout keeps Spacing="6"' -ForegroundColor Green
    } else {
        Write-Host '  CHECK: the line after priceListFrame is not a StackLayout pinned to Spacing="6"' -ForegroundColor Yellow
    }
} else {
    Write-Host "  skipped: $xaml not found - run the script from the repository root" -ForegroundColor Yellow
}

$adb  = Find-Tool 'adb'  $Adb
$aapt = Find-Tool 'aapt' $Aapt
if (-not $adb) {
    Write-Host 'adb not found. Install Android SDK "Platform-Tools" or pass -Adb <path>.' -ForegroundColor Red
    return
}

Write-Head '0. Tooling + device'
Write-Host "adb    : $adb"
Write-Host "aapt   : $(if ($aapt) { $aapt } else { 'NOT FOUND - manifest dump skipped' })"
Ensure-AdbServer
$devLines = Get-AdbDevices
$devLines | ForEach-Object { Write-Host $_ }
# Only a "device" state is usable: an unauthorized/offline device answers every later
# `adb shell` probe with an error, so it counts as no device (probes 1-6 then skip cleanly).
$script:HasDevice = [bool]($devLines | Where-Object { $_ -match '^(emulator-|[A-Za-z0-9._:-]+)\s+device\b' })
if (-not $script:HasDevice -and ($devLines | Where-Object { $_ -match '\s+(unauthorized|offline)\b' })) {
    Write-Host '  a phone is listed but unauthorized/offline - accept the USB-debugging prompt on the phone, then re-run.' -ForegroundColor Yellow
}
if ($script:HasDevice) {
    $sdk = (Invoke-Adb @('shell', 'getprop', 'ro.build.version.sdk') | Select-Object -Last 1)
    $rel = (Invoke-Adb @('shell', 'getprop', 'ro.build.version.release') | Select-Object -Last 1)
    Write-Host "device : SDK $sdk (Android $rel)"
}
if (-not $script:HasDevice) {
    Write-Host ''
    Write-Host '  NO DEVICE ATTACHED - probes 1-6 need the phone (USB debugging on). Attach it and re-run.' -ForegroundColor Yellow
    Write-Host '  Probe S above ran anyway, and -Apk <path> still works without a phone.' -ForegroundColor Yellow
}

Write-Head '1. Is the package installed, and with which identity? (Part F: versionCode 2)'
if (-not $script:HasDevice) {
    Skip-NoDevice
} else {
    $pkg = Invoke-Adb @('shell', 'dumpsys', 'package', $Package)
    if (-not $pkg) { Write-Host 'no output - device offline?' -ForegroundColor Yellow }
    $pkg | Select-String -Pattern 'versionCode|versionName|minSdk|targetSdk|flags=|pkgFlags=' |
        ForEach-Object { "  " + $_.Line.Trim() }
    Write-Host '  expected: versionCode=2 versionName=1.1 minSdk=31 targetSdk=35 (csproj L66 + TFM; Stage 5b raises targetSdk to 36)'
    Write-Host '  and pkgFlags should contain DEBUGGABLE while you are still running Debug builds (probe 2/3 need it)'
}

$prefsList = @()
if ($script:HasDevice) { $prefsList = Invoke-Adb @('shell', 'run-as', $Package, 'ls', 'shared_prefs') }
$script:RunAsBlocked = -not $script:HasDevice -or (($prefsList -join ' ') -match 'not debuggable|run-as:|Permission denied')
Write-Head '2. Settings survived the upgrade install? (default SharedPreferences)'
if (-not $script:HasDevice) {
    Skip-NoDevice
} elseif ($RunAsBlocked) {
    Write-Host "  run-as refused: $($prefsList -join ' ')" -ForegroundColor Yellow
    Write-Host '  run-as only works on a DEBUGGABLE build, i.e. a Debug build. A Release APK cannot be read this way'
    Write-Host '  (no root), and this app declares no allowBackup, so "adb backup" cannot read it either.'
    Write-Host '  On a Release build: check identity in probe 1 and use the app + widget; do the prefs diff on the'
    Write-Host '  Debug build that was installed just before it (that is the upgrade-install being tested anyway).'
} else {
    Write-Host '  ls shared_prefs:'
    $prefsList | ForEach-Object { "    $_" }
    Write-Host "  $SettingsPrefs.xml (TaxPercentage / SpotProvision must be <string>, never <float>):"
    Invoke-Adb @('shell', 'run-as', $Package, 'cat', "shared_prefs/$SettingsPrefs.xml") | ForEach-Object { "    $_" }
}

Write-Head '3. Widget cache (the placed widget keeps working across the update)'
if (-not $script:HasDevice) {
    Skip-NoDevice
} elseif ($RunAsBlocked) {
    Write-Host '  skipped: run-as refused (see probe 2).' -ForegroundColor Yellow
} else {
    Invoke-Adb @('shell', 'run-as', $Package, 'cat', "$WidgetPrefs.xml") |
        ForEach-Object { "    $_" }
    Write-Host "    keys of record: widget_data, widget_updated"
}

if ($Snapshot) {
    if (-not $script:HasDevice) {
        Write-Host '-Snapshot needs a connected phone: nothing was saved.' -ForegroundColor Red
    } elseif ($RunAsBlocked) {
        Write-Host '-Snapshot needs a debuggable build: nothing was saved.' -ForegroundColor Red
    } else {
    New-Item -ItemType Directory -Force -Path $SnapshotDir | Out-Null
    foreach ($f in @("$SettingsPrefs.xml", "$WidgetPrefs.xml")) {
        $out = Join-Path $SnapshotDir $f
        Invoke-Adb @('shell', 'run-as', $Package, 'cat', $f) | Set-Content -Path $out -Encoding UTF8
        Write-Host "saved snapshot: $out"
    }
    Write-Host 'Now install the next build (e.g. the Stage 5b MAUI 10 build) and re-run with -CompareSnapshot.'
    }
}

if ($CompareSnapshot) {
    Write-Head '3b. Snapshot diff (the H11 settings-continuity test)'
    if (-not $script:HasDevice) {
        Write-Host '  no phone attached: the "after" side of the diff would be empty, which would look like lost' -ForegroundColor Red
        Write-Host '  settings. Attach the phone and re-run -CompareSnapshot (the script stops here).' -ForegroundColor Red
        return
    }
    if (-not (Test-Path $SnapshotDir)) { Write-Host "no snapshot in $SnapshotDir" -ForegroundColor Red; return }
    # widget_updated is a timestamp that moves on its own; the test is about the settings keys.
    $ignore = @('widget_updated')
    function Get-PrefEntries([string]$text) {
        $out = @()
        foreach ($line in ($text -split '\r?\n')) {
            if ($line -match '<(string|float|boolean|int|long)\s+name="([^"]+)"[^>]*>(.*?)</') {
                $out += ('{0} {1} = {2}' -f $Matches[2], $Matches[1], $Matches[3])
            }
        }
        return $out | Where-Object { $ignore -notcontains ($_ -split '\s')[0] }
    }
    foreach ($f in Get-ChildItem $SnapshotDir -Filter *.xml) {
        $now = Get-PrefEntries ((Invoke-Adb @('shell', 'run-as', $Package, 'cat', $f.Name)) -join ([char]10))
        $was = Get-PrefEntries (Get-Content $f.FullName -Raw)
        $delta = Compare-Object -ReferenceObject @($was) -DifferenceObject @($now)
        if (-not $delta) {
            Write-Host "  $($f.Name): unchanged ($(@($now).Count) entries)" -ForegroundColor Green
        } else {
            Write-Host "  $($f.Name): CHANGED" -ForegroundColor Yellow
            $delta | ForEach-Object { "      {0} {1}" -f $_.SideIndicator, $_.InputObject }
            Write-Host '      (< = snapshot taken before the install, => = device after it)'
        }
    }
}

Write-Head '3c. Widget worker class-name continuity (H18)'
Write-Host '  WidgetUpdateWorker has no [Register]/Name= (in the legacy app either), so its Java name is'
Write-Host '  the md5-of-assembly-qualified-name callable wrapper. The assembly name changed here'
Write-Host '  (legacy Sahkonhinta_App.Android -> MAUI SahkoSpot), so that md5 name changed too - and'
Write-Host '  JobScheduler persists its jobs across an upgrade install. A stale job names a class the'
Write-Host '  new APK does not contain, which can stop the 15-minute widget refresh after the update.'
$jobs = Invoke-Adb @('shell', 'dumpsys', 'jobinfo')
$pat = [regex]::Escape($Package) + '|WidgetUpdateWorker|md5'
$mine = $jobs | Select-String -Pattern $pat
if (-not $script:HasDevice) {
    Skip-NoDevice
} elseif (-not $mine) {
    Write-Host '  no JobScheduler jobs naming this package right now (nothing persisted yet, or the app'
    Write-Host '  has not been started since boot) - re-run this probe ~15 min after opening the app.' -ForegroundColor Yellow
} else {
    $mine | Select-Object -First 25 | ForEach-Object { "    " + $_.Line.Trim() }
}
Write-Host '  Pass condition: widget_updated (probe 3) keeps advancing on its own, and this is clean:'
Write-Host "    adb logcat -d | Select-String -Pattern 'SahkoWidget|WorkManager|JobScheduler' | Select-String -Pattern 'nable|class|md5'"
Write-Host '  If a stale md5 job shows up: IMPLEMENTATION.md H18 has the one-line remedy.'

if ($aapt) {
    Write-Head '4. Merged manifest of the built APK (Part F identity + permissions)'
    $binDir = Join-Path $PSScriptRoot 'SahkoSpot\bin'
    if (-not $Apk) {
        $Apk = (Get-ChildItem $binDir -Recurse -Filter '*-Signed.apk' -ErrorAction SilentlyContinue |
                Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
        if (-not $Apk) {
            $Apk = (Get-ChildItem $binDir -Recurse -Filter '*.apk' -ErrorAction SilentlyContinue |
                    Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
        }
    }
    if (-not $Apk -or -not (Test-Path $Apk)) {
        Write-Host 'no APK under SahkoSpot\bin - build in Visual Studio first, or pass -Apk <path>.' -ForegroundColor Yellow
        $aab = Get-ChildItem $binDir -Recurse -Filter '*.aab' -ErrorAction SilentlyContinue |
               Sort-Object LastWriteTime -Descending | Select-Object -First 1
        if ($aab) {
            Write-Host "  there IS a bundle here: $($aab.FullName)" -ForegroundColor Yellow
            Write-Host '  a Release build makes an .aab AND an .apk (AndroidPackageFormats=aab;apk), so pass the .apk to this probe.'
        }
    } elseif ($Apk -match '\.aab$') {
        Write-Host "-Apk got a bundle: $Apk" -ForegroundColor Yellow
        Write-Host '  aapt (v1) cannot dump an .aab manifest (it is protobuf, Aapt2.targets sets _ProtobufFormat).'
        Write-Host "  use: aapt2 dump xmltree --file base/manifest/AndroidManifest.xml `"$Apk`""
    } else {
        Write-Host "apk: $Apk"
        $tree = & $aapt dump xmltree "$Apk" --file AndroidManifest.xml 2>&1 | ForEach-Object { $_.ToString() }
        Write-Host '  permissions:'
        $tree | Select-String -Pattern 'A: android:name.*permission' | ForEach-Object { "    " + ($_.Line -replace '.*A: android:name\(0x[0-9a-f]+\)="', '' -replace '".*', '') }
        Write-Host '  application + the four components that must survive:'
        $tree | Select-String -Pattern 'package=|versionCode=|versionName=|platformBuildVersion|targetSdkVersion|minSdkVersion|MainActivity|MainApplication|BootReceiver|PriceWidgetProvider|WidgetUpdateWorker|android:theme|android:label|appwidget-provider' |
            ForEach-Object { "    " + $_.Line.Trim() }
        Write-Host '  expected: exactly ACCESS_NETWORK_STATE, INTERNET, RECEIVE_BOOT_COMPLETED, POST_NOTIFICATIONS;'
        Write-Host '            receiver com.sahkonhinta.widget.PriceWidgetProvider with meta-data appwidget-provider;'
        Write-Host '            application android:theme=@style/MainTheme, label=SähköSpot.Android;'
        Write-Host '            package=com.companyname.s_hk_hinta_app versionCode=2 versionName=1.1 minSdk=31 targetSdk=35.'
        Write-Host "            The legacy manifest's targetSdkVersion was 34, so 35 here is the one identity number"
        Write-Host '            that is SUPPOSED to have moved; anything else in this block that moved is a finding.'
    }
}

Write-Head '5. Font parity (H13): does the shipped build really load the six fonts?'
if (-not $script:HasDevice) {
    Skip-NoDevice
} else {
    Invoke-Adb @('logcat', '-d', '-s', 'Mono', 'MonoDroid', 'Graphics', 'Microsoft.Maui', 'System.err') |
        Select-String -Pattern 'Unable to load font|Font.*not found|Failed to find font' |
        ForEach-Object { "    " + $_.Line }
    Write-Host '    no output above = no font-loading failure logged (H13: the legacy app DID fail these, so "no output" is a real change)'
}

Write-Head "5b. Expected warnings in the VS build output (read-only check; no MSBuild here)"
Write-Host '    Build > Clean Solution, then Build > Build Solution. Open View > Error List and set the'
Write-Host '    dropdown to "Build" (not "IntelliSense"), warnings included. Expect exactly this:'
Write-Host '      CS0618 x 11  MainPage.xaml: the 11 <Frame> elements (L150, 172, 202, 224, 269, 280,'
Write-Host '                   290, 312, 345, 367, 373). Frame is already [Obsolete] in MAUI 9.'
Write-Host '                   Expect 12 if <Style TargetType="Frame"> at L89 is counted as well.'
Write-Host '      CS0618 x 4   Application.MainPage: the write in App.xaml.cs L18, the reads at'
Write-Host '                   MainPage.xaml.cs L355 + L362 (alerts) and L416 (Aurora chart width).'
Write-Host '                   In a MAUI 9 Debug build the last two may be absent; all four appear on'
Write-Host '                   MAUI 10, where DisplayAlert itself is also [Obsolete] (H20).'
Write-Host '      none         CS0602 / CS8602 possible-null-dereference. Nullable is disabled in'
Write-Host '                   SahkoSpot.csproj (L29) and no file re-enables it, which is why H20'
Write-Host '                   records the Application.Current.MainPage null-dereference as theoretical.'
Write-Host '      CS0618 x 2   ListView: only after Stage 5b. ListView is NOT obsolete in MAUI 9.0.111.'
Write-Host '    Anything else, or Frame/ListView silenced by NoWarn, means the build is not the one the'
Write-Host '    plan describes (H14: no NoWarn 0618, and no Frame/Border or ListView/CollectionView'
Write-Host '    conversion before the Part F parity check).'

if ($Trigger) {
    Write-Head '6. Write-mode probes (you asked for these with -Trigger)'
    Write-Host '  forcing a widget refresh:'
    Invoke-Adb @('shell', 'am', 'broadcast', '-a', 'android.appwidget.action.APPWIDGET_UPDATE',
                 '-n', "$Package/$WidgetReceiver") | ForEach-Object { "    $_" }
    Write-Host '  note: the authoritative boot test is a real reboot. A hand-sent BOOT_COMPLETED is a'
    Write-Host '        protected broadcast and may be rejected by the framework.'
}

Write-Head 'Done. Anything unexpected here goes into IMPLEMENTATION.md Part F / Part H.'
