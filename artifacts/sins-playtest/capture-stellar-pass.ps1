param([Parameter(Mandatory)][ValidateSet('Survey', 'Cross', 'Pay', 'Wait', 'Lien', 'LienWait')][string]$Pass)

$ErrorActionPreference = 'Stop'
$cap = Join-Path $PSScriptRoot 'capture-trading-emulator.ps1'
function Save($name, $tap, $from) {
    & $cap -Name "stellar-$name" -Tap $tap -From $(if ($from) { "stellar-$from" })
}
function Input-Adb {
    & adb -s emulator-5554 @args
    if ($LASTEXITCODE -ne 0) { throw "Emulator ADB: $LASTEXITCODE" }
}
switch ($Pass) {
    Survey {
        Save opening
        Save rigil 'Rigil Kentaurus' opening
        Save comparison 'Compare more stations' rigil
        Save wolf 'Wolf 359' comparison
        Save back-rigil 'Rigil Kentaurus' wolf
        Save proxima 'Proxima Centauri' back-rigil
        Save map 'Neighborhood map' proxima
        Input-Adb shell input swipe 500 2050 500 1200 480
        Save calculation-entry
        Save calculation 'How travel is calculated' calculation-entry
        Input-Adb shell input swipe 500 500 500 2240 500
        Save top
        Save close-map 'Hide neighborhood map' top
        Save loaded 'Buy 24 Provisions' close-map
    }
    Cross {
        $tree = [xml][System.IO.File]::ReadAllText((Join-Path $PSScriptRoot 'stellar-loaded.xml'))
        $control = $tree.SelectNodes('//node[@clickable="true"]') | Where-Object {
            $_.GetAttribute('content-desc').StartsWith('Leave for Proxima Centauri') -or
            $_.GetAttribute('text').StartsWith('Leave for Proxima Centauri')
        } | Select-Object -First 1
        if (-not $control -or $control.GetAttribute('bounds') -notmatch '\[(\d+),(\d+)\]\[(\d+),(\d+)\]') {
            throw 'Cannot find the departure control in the actual loaded tree.'
        }
        $x = [int](([int]$Matches[1] + [int]$Matches[3]) / 2)
        $y = [int](([int]$Matches[2] + [int]$Matches[4]) / 2)
        Input-Adb shell input tap $x $y
        foreach ($index in 1..5) {
            $remote = "/data/local/tmp/sins-stellar-flight-$index.png"
            Input-Adb shell screencap -p $remote
            Input-Adb pull $remote (Join-Path $PSScriptRoot "stellar-flight-$index.png")
        }
        Save flight-tree
    }
    Pay {
        Save arrival
        Save sale 'Sell cargo' arrival
        Save pay 'Leave today' sale
        Save shifted 'Browse the new market' pay
    }
    Wait {
        Save wait-arrival
        Save wait-sale 'Sell cargo' wait-arrival
        Save waited 'Wait a day · no levy' wait-sale
        Save wait-shifted 'Browse the new market' waited
    }
    Lien {
        Save final-onward 'Compare more stations' wait-shifted
        Input-Adb shell input swipe 500 2130 500 865 550
        Save final-onward-list
        Save final-capella-selected 'Capella' final-onward-list
        Input-Adb shell input swipe 500 450 500 2260 480
        Save final-capella-quote
        Save final-capella-loaded 'Buy 24 Provisions' final-capella-quote
        Save final-capella-transit 'Leave for Capella' final-capella-loaded
    }
    LienWait {
        Save final-capella-arrival
        $from = 'final-capella-arrival'
        for ($i = 1; $i -le 14; $i++) {
            $next = "lien-wait-$i"
            Save $next 'Hold cargo' $from
            $from = $next
            $tree = [xml][System.IO.File]::ReadAllText((Join-Path $PSScriptRoot "stellar-$next.xml"))
            $day = $tree.SelectNodes('//node[@text]') | Where-Object { $_.GetAttribute('text') -match '^Day (?:2[3-9]|3\d) · Capella' }
            if ($day) { break }
        }
    }
}
