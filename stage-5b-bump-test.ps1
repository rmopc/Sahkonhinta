# Stage-5b bump harness: runs stage-5b-bump.ps1 against throwaway copies of the three
# files it edits, then asserts what the result must look like. Never touches the repo
# files. See IMPLEMENTATION.md, Stage 5b step 2 and H21.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$t = Join-Path $env:TEMP 'opencode\stage5b-test'
Remove-Item -Recurse -Force $t -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force (Join-Path $t 'SahkoSpot') | Out-Null

# give the script a UTF-8 BOM so PowerShell 5.1 reads the non-ASCII comments correctly
# stage-5b-bump.ps1 is run from a copy in the temp tree so that the repo files are never
# touched; the copy is rewritten with a UTF-8 BOM so PowerShell 5.1 reads the non-ASCII
# comments correctly regardless of how the file was saved.
$src = Join-Path $root 'stage-5b-bump.ps1'
$copyPath = Join-Path $t 'stage-5b-bump.ps1'
$text = [System.IO.File]::ReadAllText($src)
[System.IO.File]::WriteAllText($copyPath, $text, (New-Object System.Text.UTF8Encoding($true)))

foreach ($f in @('SahkoSpot.csproj', 'MainPage.xaml', 'MainPage.xaml.cs')) {
    Copy-Item (Join-Path $root (Join-Path 'SahkoSpot' $f)) (Join-Path $t ('SahkoSpot\' + $f))
}
$proj = Join-Path $t 'SahkoSpot'

'=== DRY RUN ==='
& $copyPath -ProjectDir $proj -DryRun | Out-String

'=== APPLY ==='
& $copyPath -ProjectDir $proj | Out-String

'=== SECOND RUN MUST REFUSE ==='
try { & $copyPath -ProjectDir $proj | Out-String } catch { "refused: " + $_.Exception.Message }

'=== DIFF vs repo originals ==='
$ErrorActionPreference = 'Continue'
foreach ($f in @('SahkoSpot.csproj', 'MainPage.xaml', 'MainPage.xaml.cs')) {
    '--- ' + $f
    $out = & git -c core.quotepath=false --no-pager diff --no-index --unified=1 --ignore-cr-at-eol (Join-Path $root ('SahkoSpot\' + $f)) (Join-Path $proj $f) 2>$null
    $out | Select-Object -Skip 4 | ForEach-Object { $_ }
}
$ErrorActionPreference = 'Stop'

'=== ASSERTIONS ON THE RESULT ==='
function Cnt($file, $needle) {
    $t = [System.IO.File]::ReadAllText($file)
    ([regex]::Matches($t, [regex]::Escape($needle))).Count
}
$pc = Join-Path $proj 'SahkoSpot.csproj'; $px = Join-Path $proj 'MainPage.xaml'; $pp = Join-Path $proj 'MainPage.xaml.cs'
$checks = @(
    @{ n = 'csproj TFM 10/android36'; v = Cnt $pc '<TargetFramework>net10.0-android36.0</TargetFramework>'; e = 1 },
    @{ n = 'csproj old TFM once (comment only)'; v = Cnt $pc 'net9.0-android35.0'; e = 1 },
    @{ n = 'csproj comment says "was MAUI 9"'; v = Cnt $pc 'band was MAUI 9 / API 35 through Stage 5'; e = 1 },
    @{ n = 'csproj comment "Stage 5b bumped it"'; v = Cnt $pc 'Stage 5b bumped it to net10.0-android36.0'; e = 1 },
    @{ n = 'csproj Work 2.12.0';      v = Cnt $pc '<PackageReference Include="Xamarin.AndroidX.Work.Runtime" Version="2.12.0" />'; e = 1 },
    @{ n = 'csproj F10 comment intact'; v = Cnt $pc 'F10: the legacy'; e = 1 },
    @{ n = 'xaml SafeAreaEdges';      v = Cnt $px 'SafeAreaEdges="Container"'; e = 2 },
    @{ n = 'xaml HINNAT line';        v = Cnt $px '<ContentPage Title="HINNAT" SafeAreaEdges="Container" BackgroundColor='; e = 1 },
    @{ n = 'xaml ASETUKSET line';     v = Cnt $px '<ContentPage Title="ASETUKSET" SafeAreaEdges="Container" BackgroundColor='; e = 1 },
    @{ n = 'cs DisplayAlertAsync';    v = Cnt $pp 'DisplayAlertAsync('; e = 4 },
    @{ n = 'cs old DisplayAlert gone'; v = Cnt $pp 'DisplayAlert('; e = 0 },
    @{ n = 'cs MainPage reads gone (H20 override)'; v = Cnt $pp 'Application.Current.MainPage'; e = 0 },
    @{ n = 'csproj Service pin bumped'; v = Cnt $pc '<PackageReference Include="Xamarin.AndroidX.Lifecycle.Service" Version="2.11.0.1" />'; e = 1 },
    @{ n = 'csproj old Service pin gone'; v = Cnt $pc 'Lifecycle.Service" Version="2.8.7.3"'; e = 0 }
)
foreach ($c in $checks) { '{0,-32} got={1} want={2} {3}' -f $c.n, $c.v, $c.e, $(if ($c.v -eq $c.e) { 'OK' } else { 'FAIL' }) }

'=== ENCODING / LINE-ENDING INTEGRITY ==='
foreach ($f in @('SahkoSpot.csproj', 'MainPage.xaml', 'MainPage.xaml.cs')) {
    $o = Join-Path $root ('SahkoSpot\' + $f); $n = Join-Path $proj $f
    $ob = [System.IO.File]::ReadAllBytes($o); $nb = [System.IO.File]::ReadAllBytes($n)
    $ot = [System.IO.File]::ReadAllText($o); $nt = [System.IO.File]::ReadAllText($n)
    $row = [pscustomobject]@{
        File = $f
        bomOrig = ($ob[0] -eq 0xEF); bomNew = ($nb[0] -eq 0xEF)
        crlfOrig = [regex]::Matches($ot, "`r`n").Count; crlfNew = [regex]::Matches($nt, "`r`n").Count
        lfOnlyOrig = ([regex]::Matches($ot, "(?<!`r)`n")).Count; lfOnlyNew = ([regex]::Matches($nt, "(?<!`r)`n")).Count
        linesOrig = ($ot -split "`n").Count; linesNew = ($nt -split "`n").Count
    }
    $row | Format-Table -AutoSize | Out-String
}
