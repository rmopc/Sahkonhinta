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
    & $adb @adbg 2>&1 | ForEach-Object { $_.ToString() }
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

$adb  = Find-Tool 'adb'  $Adb
$aapt = Find-Tool 'aapt' $Aapt
if (-not $adb) {
    Write-Host 'adb not found. Install Android SDK "Platform-Tools" or pass -Adb <path>.' -ForegroundColor Red
    return
}

Write-Head '0. Tooling + device'
Write-Host "adb    : $adb"
Write-Host "aapt   : $(if ($aapt) { $aapt } else { 'NOT FOUND - manifest dump skipped' })"
Invoke-Adb @('devices', '-l')
$sdk = (Invoke-Adb @('shell', 'getprop', 'ro.build.version.sdk') | Select-Object -Last 1)
$rel = (Invoke-Adb @('shell', 'getprop', 'ro.build.version.release') | Select-Object -Last 1)
Write-Host "device : SDK $sdk (Android $rel)"

Write-Head '1. Is the package installed, and with which identity? (Part F: versionCode 2)'
$pkg = Invoke-Adb @('shell', 'dumpsys', 'package', $Package)
if (-not $pkg) { Write-Host 'no output - device offline?' -ForegroundColor Yellow }
$pkg | Select-String -Pattern 'versionCode|versionName|minSdk|targetSdk|flags=|pkgFlags=' |
    ForEach-Object { "  " + $_.Line.Trim() }
Write-Host '  expected: versionCode=2 versionName=1.1 minSdk=35 targetSdk=35 (Stage 5b raises targetSdk to 36)'

Write-Head '2. Settings survived the upgrade install? (default SharedPreferences)'
Write-Host "  ls shared_prefs:"
Invoke-Adb @('shell', 'run-as', $Package, 'ls', 'shared_prefs') | ForEach-Object { "    $_" }
Write-Host "  $SettingsPrefs.xml (TaxPercentage / SpotProvision must be <string>, never <float>):"
Invoke-Adb @('shell', 'run-as', $Package, 'cat', "shared_prefs/$SettingsPrefs.xml") | ForEach-Object { "    $_" }

Write-Head '3. Widget cache (the placed widget keeps working across the update)'
Invoke-Adb @('shell', 'run-as', $Package, 'cat', "$WidgetPrefs.xml") |
    ForEach-Object { "    $_" }
Write-Host "    keys of record: widget_data, widget_updated"

if ($Snapshot) {
    New-Item -ItemType Directory -Force -Path $SnapshotDir | Out-Null
    foreach ($f in @("$SettingsPrefs.xml", "$WidgetPrefs.xml")) {
        $out = Join-Path $SnapshotDir $f
        Invoke-Adb @('shell', 'run-as', $Package, 'cat', $f) | Set-Content -Path $out -Encoding UTF8
        Write-Host "saved snapshot: $out"
    }
    Write-Host 'Now install the next build (e.g. the Stage 5b MAUI 10 build) and re-run with -CompareSnapshot.'
}

if ($CompareSnapshot) {
    Write-Head '3b. Snapshot diff (the H11 settings-continuity test)'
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

if ($aapt) {
    Write-Head '4. Merged manifest of the built APK (Part F identity + permissions)'
    if (-not $Apk) {
        $Apk = (Get-ChildItem 'SahkoSpot\bin' -Recurse -Filter '*-Signed.apk' -ErrorAction SilentlyContinue |
                Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
        if (-not $Apk) {
            $Apk = (Get-ChildItem 'SahkoSpot\bin' -Recurse -Filter '*.apk' -ErrorAction SilentlyContinue |
                    Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
        }
    }
    if (-not $Apk -or -not (Test-Path $Apk)) {
        Write-Host 'no APK under SahkoSpot\bin - build in Visual Studio first, or pass -Apk <path>.' -ForegroundColor Yellow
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
        Write-Host '            application android:theme=@style/MainTheme, label=SähköSpot.Android'
    }
}

Write-Head '5. Font parity (H13): does the shipped build really load the six fonts?'
Invoke-Adb @('logcat', '-d', '-s', 'Mono', 'MonoDroid', 'Graphics', 'Microsoft.Maui', 'System.err') |
    Select-String -Pattern 'Unable to load font|Font.*not found|Failed to find font' |
    ForEach-Object { "    " + $_.Line }
Write-Host '    no output above = no font-loading failure logged (H13: the legacy app DID fail these, so "no output" is a real change)'

if ($Trigger) {
    Write-Head '6. Write-mode probes (you asked for these with -Trigger)'
    Write-Host '  forcing a widget refresh:'
    Invoke-Adb @('shell', 'am', 'broadcast', '-a', 'android.appwidget.action.APPWIDGET_UPDATE',
                 '-n', "$Package/$WidgetReceiver") | ForEach-Object { "    $_" }
    Write-Host '  note: the authoritative boot test is a real reboot. A hand-sent BOOT_COMPLETED is a'
    Write-Host '        protected broadcast and may be rejected by the framework.'
}

Write-Head 'Done. Anything unexpected here goes into IMPLEMENTATION.md Part F / Part H.'
