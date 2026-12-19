<#
.SYNOPSIS
    Stage 5b (IMPLEMENTATION.md '-> Stage 5b, step 2): the MAUI 10 / API 36 bump, as one
    mechanical, reviewable change. Run it AFTER the .NET 10 SDK + 10-band workloads and
    platforms;android-36 / build-tools;36.0.0 are installed, then compile in Visual Studio.

.DESCRIPTION
    Nine edits. Eight are impossible to prepare earlier because the replacement API does not
    exist at MAUI 9.0.111 (H11 §2, H20); the ninth exists because of the 2026-12-19 NU1608
    fix and must move in lockstep with Work.Runtime, or the old pin becomes a downgrade
    (NU1605):
      1. SahkoSpot.csproj  TargetFramework  net9.0-android35.0 -> net10.0-android36.0
      2. SahkoSpot.csproj  Xamarin.AndroidX.Work.Runtime 2.9.0 -> the 36-band package
      3. SahkoSpot.csproj  Xamarin.AndroidX.Lifecycle.Service 2.8.7.3 -> Work.Runtime's Service floor
      4. SahkoSpot.csproj  the toolchain comment, so it does not keep describing MAUI 9
      5. MainPage.xaml     SafeAreaEdges="Container" on both ContentPages (H11 §2)
      6. MainPage.xaml.cs  await DisplayAlert( -> await DisplayAlertAsync(  x4 (H20)
    Every edit is applied as exact literal text; if a pattern is missing or appears an
    unexpected number of times, the script stops without writing anything. File encodings
    (BOM or no BOM) and line endings are preserved byte-for-byte around the edit.

.PARAMETER ProjectDir
    Defaults to SahkoSpot next to this script.

.PARAMETER WorkRuntimeVersion
    AndroidX Work.Runtime version to pin at the bump. 2.12.0 is the version that targets
    net10.0-android36.0 (F-table); check nuget.org for something newer on the day.

.PARAMETER LifecycleServiceVersion
    The Lifecycle.Service pin that must track Work.Runtime's Service floor. 2.11.0.1 is the
    floor of Work.Runtime 2.12.0 (nuspec-verified 2026-12-19). If -WorkRuntimeVersion is
    changed to something else, check that version's nuspec for its Lifecycle.Service floor
    and pass the matching value here.

.PARAMETER DryRun
    Report what would change; write nothing.

.EXAMPLE
    .\stage-5b-bump.ps1 -DryRun
    .\stage-5b-bump.ps1
#>
[CmdletBinding()]
param(
    [string] $ProjectDir = (Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) 'SahkoSpot'),
    [string] $WorkRuntimeVersion = '2.12.0',
    [string] $LifecycleServiceVersion = '2.11.0.1',
    [switch] $DryRun
)

$ErrorActionPreference = 'Stop'

$plan = @()

function Add-Edit([string] $file, [string] $oldText, [string] $newText, [int] $expected, [string] $why) {
    $script:plan += [pscustomobject]@{
        File = $file; Old = $oldText; New = $newText; Expected = $expected; Why = $why
    }
}

$csproj   = Join-Path $ProjectDir 'SahkoSpot.csproj'
$xaml     = Join-Path $ProjectDir 'MainPage.xaml'
$pageCs   = Join-Path $ProjectDir 'MainPage.xaml.cs'

Add-Edit $csproj '<TargetFramework>net9.0-android35.0</TargetFramework>' `
              '<TargetFramework>net10.0-android36.0</TargetFramework>' 1 `
              'TFM: MAUI 10 + compileSdk/targetSdk 36 (H11 §1, H15)'
Add-Edit $csproj '<PackageReference Include="Xamarin.AndroidX.Work.Runtime" Version="2.9.0" />' `
              ('<PackageReference Include="Xamarin.AndroidX.Work.Runtime" Version="' + $WorkRuntimeVersion + '" />') 1 `
              'Work.Runtime 2.9.0 has no net10.0-android36.0 asset group (F10 table); 2.12.0 is the 36-band pin'
Add-Edit $csproj '<PackageReference Include="Xamarin.AndroidX.Lifecycle.Service" Version="2.8.7.3" />' `
              ('<PackageReference Include="Xamarin.AndroidX.Lifecycle.Service" Version="' + $LifecycleServiceVersion + '" />') 1 `
              'the 2026-12-19 NU1608 pin must track Work.Runtime''s Service floor: 2.12.0 requires Service 2.11.0.1 (nuspec-verified 2026-12-19); leaving 2.8.7.3 past the bump would be a downgrade -> NU1605'
Add-Edit $csproj 'installable MAUI band is therefore MAUI 9 / API 35, so the TFM is net9.0-android35.0 and' `
              'installable MAUI band was MAUI 9 / API 35 through Stage 5, so the TFM was net9.0-android35.0' 1 `
              'the header comment must not keep claiming a MAUI 9 TFM after the bump'
Add-Edit $csproj 'not the net10.0-android the plan names. Moving to MAUI 10 starts with this one line plus the' `
              'not the net10.0-android the plan named. Stage 5b bumped it to net10.0-android36.0 plus the' 1 `
              'same comment, second line'
Add-Edit $xaml '<ContentPage Title="HINNAT" ' `
              '<ContentPage Title="HINNAT" SafeAreaEdges="Container" ' 1 `
              'HINNAT page (L131): MAUI 10 ContentPage is edge-to-edge by default (H11 §2)'
Add-Edit $xaml '<ContentPage Title="ASETUKSET" ' `
              '<ContentPage Title="ASETUKSET" SafeAreaEdges="Container" ' 1 `
              'ASETUKSET page (L335): same (H11 §2)'
Add-Edit $pageCs 'await DisplayAlert(' 'await DisplayAlertAsync(' 4 `
              'all four call sites are bare awaits since the 2026-12-19 cleanup (H20 override): two in FetchJsonDataAsync, two in OnEntryUnfocused. DisplayAlert is [Obsolete] at 10.0.130 and DisplayAlertAsync does not exist at 9.0.111, so this rename is a 5b-only change (H20)'

# ---------------------------------------------------------------- plan validation
# Edits are applied in order against the in-memory text of each file, so two edits to the
# same file compose instead of clobbering each other. Nothing is written until every edit
# has matched exactly the expected number of times.
$texts = @{}      # file path -> current text
$boms  = @{}      # file path -> had a UTF-8 BOM
$order = @()      # file paths, first-seen order

foreach ($e in $plan) {
    if (-not $texts.ContainsKey($e.File)) {
        if (-not (Test-Path -LiteralPath $e.File)) { throw "not found: $($e.File)" }
        $bytes = [System.IO.File]::ReadAllBytes($e.File)
        $hasBom = ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF)
        $text = [System.Text.Encoding]::UTF8.GetString($bytes)
        if ($hasBom) { $text = $text.Substring(1) }      # drop the decoded BOM marker
        $texts[$e.File] = $text
        $boms[$e.File] = $hasBom
        $order += $e.File
    }
    $text = $texts[$e.File]
    $hits = ([regex]::Matches($text, [regex]::Escape($e.Old))).Count
    if ($hits -ne $e.Expected) {
        throw "$($e.File): pattern occurred $hits time(s), expected $($e.Expected). Aborting, nothing written.`n  pattern: $($e.Old)"
    }
    if ($text.Contains($e.New)) { throw "$($e.File): already contains the replacement, looks done: $($e.New)" }
    # literal (not regex) replace: split on the old text and rejoin with the new text, so
    # nothing in the replacement can be misread as a substitution pattern
    $texts[$e.File] = [string]::Join($e.New, [string[]]($text.Split([string[]]@($e.Old), [System.StringSplitOptions]::None)))
    "would change  {0}`n            {1}" -f $e.File, $e.Why
}

if ($DryRun) { "`nDry run: nothing written."; return }

foreach ($f in $order) {
    $enc = New-Object System.Text.UTF8Encoding($boms[$f])
    [System.IO.File]::WriteAllText($f, $texts[$f], $enc)
    "written       {0} (BOM preserved: {1})" -f $f, $boms[$f]
}

"`nStage 5b code edits applied. Now, in order:"
"  1. Compile in Visual Studio and paste the warning list: expect CS0618 for the 2 ListView's"
"     only (Frame became Border on 2026-12-10 and the Application.MainPage sites are gone since"
"     2026-12-19; the DisplayAlert CS0618 is gone because of the rename)."
"     Microsoft.Extensions.Logging.Debug stays at 9.0.8 on purpose - it resolves through its"
"     net9.0/netstandard2.0 asset group. Only touch it if the restore complains."
"  2. part-f-checks.ps1 -Snapshot, deploy, then part-f-checks.ps1 -CompareSnapshot (H11 §3)."
"  3. Look at the Aurora page under the status bar and the gesture pill (H11 §2)."
"Nothing here touched git; commit as 'stage-5b: MAUI 10 / net10.0-android36.0'."
