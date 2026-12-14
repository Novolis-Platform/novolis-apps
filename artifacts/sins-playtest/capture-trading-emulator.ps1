param(
    [Parameter(Mandatory)][ValidatePattern('^[a-z0-9-]+$')][string]$Name,
    [string]$Tap,
    [string]$From
)

$ErrorActionPreference = 'Stop'
function Invoke-EmulatorAdb {
    & adb -s emulator-5554 @args
    if ($LASTEXITCODE -ne 0) { throw "ADB ended with $LASTEXITCODE" }
}

if ($Tap) {
    if (-not $From) { throw 'Specify a captured UI tree before tapping.' }
    $tree = [xml][System.IO.File]::ReadAllText((Join-Path $PSScriptRoot "$From.xml"))
    $control = $tree.SelectNodes('//node[@clickable="true"]') | Where-Object {
        ($_.GetAttribute('content-desc').StartsWith($Tap, [StringComparison]::OrdinalIgnoreCase) -or
         $_.GetAttribute('text').StartsWith($Tap, [StringComparison]::OrdinalIgnoreCase)) -and
         $_.GetAttribute('enabled') -eq 'true'
    } | Select-Object -First 1
    if (-not $control) { throw "No visible enabled control starting '$Tap' in $From" }
    if ($control.GetAttribute('bounds') -notmatch '\[(\d+),(\d+)\]\[(\d+),(\d+)\]') { throw 'Missing control bounds' }
    $x = [int](([int]$Matches[1] + [int]$Matches[3]) / 2)
    $y = [int](([int]$Matches[2] + [int]$Matches[4]) / 2)
    Invoke-EmulatorAdb shell input tap $x $y
}

$remote = "/data/local/tmp/sins-$Name"
$dump = Invoke-EmulatorAdb shell uiautomator dump "$remote.xml"
if (($dump -join "`n") -notmatch 'dumped to:') { throw "Android did not produce a fresh tree: $dump" }
$xmlPath = Join-Path $PSScriptRoot "$Name.xml"
Invoke-EmulatorAdb pull "$remote.xml" $xmlPath
Invoke-EmulatorAdb shell screencap -p "$remote.png"
Invoke-EmulatorAdb pull "$remote.png" (Join-Path $PSScriptRoot "$Name.png")
$snapshot = [xml][System.IO.File]::ReadAllText($xmlPath)
$snapshot.SelectNodes('//node[@package="com.novolis.sins"]') | ForEach-Object {
    $label = $_.GetAttribute('content-desc')
    if (-not $label) { $label = $_.GetAttribute('text') }
    if ($label) { "$($_.GetAttribute('bounds')) $label" }
}
