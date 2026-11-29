<#
.SYNOPSIS
Runs UI steps in the isolated, muted QA player without using the desktop mouse or keyboard.
.EXAMPLE
.\Tools\Invoke-BackgroundUnity.ps1 -Steps 'capture','click:Button_Coop','buttons','capture'
.EXAMPLE
.\Tools\Invoke-BackgroundUnity.ps1 -Steps 'shop','capture'
.DESCRIPTION
Steps run from a fresh main menu. Use buttons to list clickable names and captions, click:<name or caption>
to press one, tap:x,y to press a button using PNG coordinates from the top left, capture for a PNG,
shop to enter with three bots, standings to verify their first placement and ranking, or pause for the pause menu. Results are in
Library/BackgroundUnity. Build with Tools/Co-op QA/Build isolated Windows player after changing game code.
#>
[CmdletBinding()]
param(
    [ValidateCount(1,64)][string[]]$Steps = @('capture','click:Button_Coop','buttons','capture'),
    [string]$QAPlayer = (Join-Path $env:TEMP 'TCGCoopShopQA/player/CoopShopQA.exe')
)
$ErrorActionPreference = 'Stop'
foreach ($step in $Steps) {
    if ($step -cnotmatch '^(buttons|capture|shop|standings|pause|click:[^\r\n]+|tap:\d{1,5},\d{1,5})\z') { throw "Unknown step: $step" }
}
$data = Join-Path (Split-Path $QAPlayer) (([IO.Path]::GetFileNameWithoutExtension($QAPlayer)) + '_Data')
$version = Join-Path $data 'background-qa.version'
if (!(Test-Path -LiteralPath $version) -or [IO.File]::ReadAllText($version) -cne '1') {
    throw 'Build the QA player in Unity with Tools/Co-op QA/Build isolated Windows player.'
}
$results = Join-Path (Split-Path $PSScriptRoot) 'Library/BackgroundUnity'
$run = [IO.Directory]::CreateDirectory((Join-Path $results ([guid]::NewGuid().ToString('N')))).FullName
[IO.File]::WriteAllLines((Join-Path $run 'steps.txt'), $Steps)
$arguments = @('-force-d3d11','-screen-width','1280','-screen-height','720','-screen-fullscreen','0',
    '-coop-qa-case','background','-coop-qa-peer','1','-coop-qa-dir',$run,'-logFile',(Join-Path $run 'player.log'))
$launcher = Join-Path $PSScriptRoot 'Start-MutedUnityQA.ps1'
$player = & $launcher -QAPlayer $QAPlayer -ProofDirectory $run -PlayerArguments $arguments -PassThru
try {
    $deadline = [DateTime]::UtcNow.AddSeconds(120 * (1 + $Steps.Count))
    while (!$player.WaitForExit(300)) {
        if ([DateTime]::UtcNow -ge $deadline) { throw "Background player timed out. See $run" }
    }
    $failure = Join-Path $run 'fail-1'
    if (Test-Path -LiteralPath $failure) { throw ([IO.File]::ReadAllText($failure) + " See $run") }
    if ($player.ExitCode -ne 0 -or !(Test-Path -LiteralPath (Join-Path $run 'pass-1'))) {
        throw "Background player exited without completing the steps. See $run"
    }
    $run
}
finally {
    try {
        if (!$player.HasExited) { $player.Kill(); $player.WaitForExit() }
    } finally { $player.Dispose() }
}
