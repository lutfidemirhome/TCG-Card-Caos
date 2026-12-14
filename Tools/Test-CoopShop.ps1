<#
.SYNOPSIS
Runs shop regressions in isolated, muted Windows players. Build the player with Tools/Co-op QA in Unity first.
.EXAMPLE
./Tools/Test-CoopShop.ps1 -Cases store,pressure
#>
[CmdletBinding()]
param(
    [ValidateSet('store','gallery','legacy','hands','aisle','render-tour','endurance','finish-shop','upper-shop','full-shop','pressure','crash-before','crash-ack','crash-after','crash-psa','dense-seed','dense-join','dense-resume','aim-shop','busy-empty','busy-full','throw-shop','guest-burst','skills')]
    [string[]]$Cases = @('store','gallery','legacy','upper-shop','full-shop','pressure','crash-before','crash-ack','crash-after','crash-psa'),
    [string]$PlayerPath = (Join-Path $env:TEMP 'TCGCoopShopQA/player/CoopShopQA.exe'),
    [string]$FixtureDirectory,
    [switch]$Tour1080p
)
$ErrorActionPreference = 'Stop'
$player = Get-Item -LiteralPath $PlayerPath
$launcher = Join-Path $PSScriptRoot 'Start-MutedUnityQA.ps1'
$guard = Join-Path $player.DirectoryName 'MutedUnityQA.exe'
$results = Join-Path (Split-Path $PSScriptRoot) 'Library/CoopShopQA'
$run = Join-Path $results ((Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [Guid]::NewGuid().ToString('N').Substring(0,8))
$null = [IO.Directory]::CreateDirectory($run)
if ($FixtureDirectory) {
    foreach ($name in 'dense.json','plan.tsv','almost.json') {
        $inputFile = Join-Path $FixtureDirectory $name
        if (Test-Path -LiteralPath $inputFile) { Copy-Item -LiteralPath $inputFile -Destination $run }
    }
}

function Start-Peer($number, $scenario, $folder) {
    $fullHdTour = $scenario -eq 'render-tour' -and $Tour1080p
    $width, $height = if ($scenario -in @('busy-empty','busy-full') -or $fullHdTour) { 1920, 1080 } elseif ($scenario -in @('endurance','hands','aisle')) { 1280, 720 } else { 800, 450 }
    $arguments = @('-force-d3d11', '-screen-width', "$width", '-screen-height', "$height",
        '-coop-qa-case', $scenario, '-coop-qa-dir', $folder, '-coop-qa-peer', "$number",
        '-logFile', (Join-Path $folder "$scenario-$number.log"))
    if ($fullHdTour) { $arguments += @('-coop-qa-tour-height','1080') }
    if ($scenario -in @('full-shop','upper-shop','dense-join','throw-shop','guest-burst') -or ($number -ne 1 -and $scenario -in @('busy-empty','busy-full'))) { $arguments += '-nographics' }
    & $launcher -QAPlayer $player.FullName -ProofDirectory $folder -PlayerArguments $arguments -PassThru
}

function Stop-OwnedPeer($process, $folder) {
    if ($process.HasExited) { return }
    $instance = Get-CimInstance Win32_Process -Filter "ProcessId=$($process.Id)"
    if (!$instance -and $process.HasExited) { return }
    if ($instance.ExecutablePath -ine $guard -or !$instance.CommandLine.Contains($folder) -or
        !$instance.CommandLine.Contains('-coop-qa-case')) {
        throw "Unexpected process with PID $($process.Id)."
    }
    $process.Kill()
    if (!$process.WaitForExit(10000)) { throw "Could not stop QA PID $($process.Id)." }
}

function Assert-Peers($folder, $numbers) {
    $failure = Get-ChildItem -LiteralPath $folder -Filter 'fail-*' | Select-Object -First 1
    if ($failure) { throw [IO.File]::ReadAllText($failure.FullName) }
    foreach ($number in $numbers) {
        if (!(Test-Path -LiteralPath (Join-Path $folder "pass-$number"))) {
            throw "Missing completion marker for player $number in $folder."
        }
    }
}

$failed = @()
foreach ($scenario in ($Cases | Select-Object -Unique)) {
    $folder = [IO.Directory]::CreateDirectory((Join-Path $run $scenario)).FullName
    $processes = @()
    $singlePlayerTest = $scenario -in @('store','gallery','legacy','hands','aisle','render-tour','endurance','finish-shop','dense-seed','aim-shop')
    $numbers = if ($singlePlayerTest) { 1 } else { 1..4 }
    $saveLock = $null
    $ownsSaveLock = $false
    try {
        $required = switch ($scenario) {
            'dense-join'   { 'dense.json','plan.tsv' }
            'dense-resume' { 'almost.json','plan.tsv' }
            'busy-empty'   { 'dense.json' }
            'busy-full'    { 'dense.json' }
        }
        foreach ($file in $required) {
            if (!(Test-Path -LiteralPath (Join-Path $run $file) -PathType Leaf)) {
                throw "Missing $file for $scenario. Run dense-seed,dense-join first or supply -FixtureDirectory."
            }
        }
        # Only these two scenarios enter single player and touch its shared QA save slot.
        if ($scenario -in @('store','gallery')) {
            $saveLock = [Threading.Mutex]::new($false, 'Local\OddForge-CoopShopQA-Store')
            try { $ownsSaveLock = $saveLock.WaitOne(0) }
            catch [Threading.AbandonedMutexException] { $ownsSaveLock = $true }
            if (!$ownsSaveLock) { throw 'Another shop test is using the isolated solo save.' }
        }
        if ($scenario -eq 'legacy') {
            Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'tests/fixtures/pre-gallery-room-v2.json') -Destination (Join-Path $folder 'legacy.json')
        }
        foreach ($number in $numbers) { $processes += Start-Peer $number $scenario $folder }
        $seconds = if ($scenario -eq 'finish-shop') { 7350 } elseif ($scenario -eq 'endurance') { 3850 } elseif ($scenario -eq 'render-tour') { 480 } elseif ($scenario -eq 'store') { 1800 } elseif ($scenario -in @('full-shop','upper-shop','dense-seed','dense-join','dense-resume','busy-full','busy-empty','throw-shop','guest-burst')) { 900 } else { 240 }
        $deadline = [DateTime]::UtcNow.AddSeconds($seconds)
        $terminated = $false
        while (@($processes | Where-Object { !$_.HasExited }).Count -gt 0) {
            Assert-Peers $folder @()
            if ([DateTime]::UtcNow -ge $deadline) { throw "Timed out in $scenario." }
            if (!$terminated -and $scenario.StartsWith('crash') -and (Test-Path -LiteralPath "$folder/kill-ready")) {
                if ([int](Get-Content -LiteralPath "$folder/host-pid") -ne $processes[0].Id) { throw 'Host PID mismatch.' }
                Stop-OwnedPeer $processes[0] $folder
                Set-Content -LiteralPath "$folder/windows-termination" -Value "PID $($processes[0].Id) stopped at $scenario"
                $terminated = $true
            }
            Start-Sleep -Milliseconds 140
        }
        if ($scenario.StartsWith('crash')) {
            if (!$terminated) { throw 'Host did not reach the requested termination point.' }
            Assert-Peers $folder (2..4)
            $recovery = Start-Peer 1 ($scenario.Replace('crash','recover')) $folder
            $processes += $recovery
            if (!$recovery.WaitForExit(90000)) { throw 'Recovery timed out.' }
        }
        Assert-Peers $folder $numbers
        [IO.File]::WriteAllText("$folder/result", 'PASS')
        Write-Output "PASS $scenario"
    }
    catch {
        $failed += $scenario
        [IO.File]::WriteAllText("$folder/result", "FAIL $_")
        Write-Warning "$scenario failed. $_"
    }
    finally {
        foreach ($process in $processes) {
            Stop-OwnedPeer $process $folder
            $process.Dispose()
        }
        if ($ownsSaveLock) { $saveLock.ReleaseMutex() }
        if ($saveLock) { $saveLock.Dispose() }
    }
}
Write-Output "Reports: $run"
if ($failed.Count) { throw "Failed shop regressions: $($failed -join ', ')" }
