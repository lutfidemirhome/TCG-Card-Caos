<#
.SYNOPSIS
Starts an isolated Windows QA player only after its own WASAPI sessions read muted at volume zero.
.EXAMPLE
.\Tools\Start-MutedUnityQA.ps1 -SelfTest
.EXAMPLE
$p = .\Tools\Start-MutedUnityQA.ps1 -QAPlayer $qaExe -ProofDirectory $runDir -PlayerArguments @('-logFile', "$runDir\player.log") -PassThru
#>
[CmdletBinding(DefaultParameterSetName='Player')]
param(
    [Parameter(Mandatory,ParameterSetName='Player')][string]$QAPlayer,
    [Parameter(Mandatory,ParameterSetName='SelfTest')][switch]$SelfTest,
    [Parameter(Mandatory,ParameterSetName='Player')][Parameter(ParameterSetName='SelfTest')][string]$ProofDirectory,
    [Parameter(ParameterSetName='Player')][string[]]$PlayerArguments=@(),
    [Parameter(ParameterSetName='Player')][switch]$PrepareOnly,
    [Parameter(ParameterSetName='Player')][switch]$PassThru
)
$ErrorActionPreference='Stop'
$source = Join-Path $PSScriptRoot 'MutedUnityQA.cs'
$desktopSource = Join-Path $PSScriptRoot 'UnityQaDesktop.cs'
$cache = Join-Path (Split-Path $PSScriptRoot) 'Library\MutedAudioQA'
[void][IO.Directory]::CreateDirectory($cache)
# Two simultaneous peer launches share one generated binary and one data junction.
$buildLock = [Threading.Mutex]::new($false, 'Local\OddForge-MutedUnityQA-Prepare')
try {
    try { $locked = $buildLock.WaitOne(30000) }
    catch [Threading.AbandonedMutexException] { $locked = $true }
    if (!$locked) { throw 'Timed out waiting for QA launcher preparation.' }
    if ($SelfTest) {
        $folder = $cache
        if (!$ProofDirectory) { $ProofDirectory = $cache }
        $arguments = @('--self-test')
    } else {
        $player = Get-Item -LiteralPath $QAPlayer
        if ($player.PSIsContainer -or $player.Extension -ne '.exe' -or $player.BaseName -eq 'MutedUnityQA') { throw 'Expected a generated isolated Unity player .exe.' }
        $folder = $player.DirectoryName
        $data = Join-Path $folder ($player.BaseName + '_Data')
        $identity = @(Get-Content -LiteralPath (Join-Path $data 'app.info'))
        if ($identity.Length -lt 2 -or $identity[0] -cnotin @('OddForge QA Lab','OddForgeQA')) { throw 'Only isolated QA company builds can be launched.' }
        if (!(Test-Path -LiteralPath (Join-Path $folder 'UnityPlayer.dll') -PathType Leaf)) { throw 'Missing UnityPlayer.dll.' }
        if ($PlayerArguments -contains '-dataFolder' -or $PlayerArguments -contains '--self-test') { throw 'Reserved QA launch option.' }
        $alias = Join-Path $folder 'MutedUnityQA_Data'
        if (!(Test-Path -LiteralPath $alias)) { $null = New-Item -ItemType Junction -Path $alias -Target $data }
        $junction = Get-Item -LiteralPath $alias -Force
        if ($junction.LinkType -ne 'Junction' -or [IO.Path]::GetFullPath([string]$junction.Target) -ne [IO.Path]::GetFullPath($data)) {
            throw "Unexpected QA data link at $alias"
        }
        $arguments = @('-batchmode','-disableaudio') + @($PlayerArguments | Where-Object { $_ -notin @('-batchmode','-disableaudio') })
    }
    $binary = Join-Path $folder 'MutedUnityQA.exe'
    $fingerprint = Join-Path $folder 'MutedUnityQA.sha256'
    $hash = ((Get-FileHash -LiteralPath $source,$desktopSource -Algorithm SHA256).Hash) -join '-'
    if (!(Test-Path -LiteralPath $binary) -or !(Test-Path -LiteralPath $fingerprint) -or (Get-Content -LiteralPath $fingerprint -Raw).Trim() -ne $hash) {
        if ((Test-Path -LiteralPath $binary) -and !(Test-Path -LiteralPath $fingerprint)) { throw "Refusing to overwrite unknown file $binary" }
        $build = Join-Path $folder ('MutedUnityQA.' + [Guid]::NewGuid().ToString('N') + '.exe')
        try {
            $compiler = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
            & $compiler /nologo /optimize+ /platform:x64 /target:exe "/out:$build" $source $desktopSource
            if ($LASTEXITCODE -ne 0) { throw 'Windows audio guard build failed.' }
            [IO.File]::Copy($build,$binary,$true)
            [IO.File]::WriteAllText($fingerprint,$hash)
        } finally { if (Test-Path -LiteralPath $build) { Remove-Item -LiteralPath $build -Force } }
    }
} finally {
    if ($locked) { $buildLock.ReleaseMutex() }
    $buildLock.Dispose()
}
if ($PrepareOnly) { return $binary }
if (!$SelfTest -and 'disableaudio=1' -cnotin [IO.File]::ReadAllLines((Join-Path $data 'boot.config'))) {
    throw 'Isolated player boot.config must include its native startup setting disableaudio=1.'
}
$proof = [IO.Directory]::CreateDirectory($ProofDirectory).FullName
# CommandLineToArgvW encoding, including empty, quoted and trailing-backslash arguments.
$quoted = foreach ($argValue in $arguments) {
    '"' + ((($argValue -replace '(\\*)"','$1$1\"') -replace '(\\+)$','$1$1')) + '"'
}
$start = New-Object Diagnostics.ProcessStartInfo
$start.FileName = $binary
$start.WorkingDirectory = $folder
$start.Arguments = $quoted -join ' '
$start.UseShellExecute = $false
$start.CreateNoWindow = $true
$start.WindowStyle = [Diagnostics.ProcessWindowStyle]::Hidden
$start.EnvironmentVariables['TCG_MUTED_QA_PROOF_DIR'] = $proof
if (!('UnityQaDesktop' -as [type])) { Add-Type -Path $desktopSource }
$process = [UnityQaDesktop]::Start($start, $proof)
if ($PassThru) { return $process }
$process.WaitForExit()
$log = Join-Path $proof ("audio-guard-{0}.log" -f $process.Id)
if (Test-Path -LiteralPath $log) { Get-Content -LiteralPath $log }
if ($process.ExitCode -ne 0) { throw "QA process exited $($process.ExitCode). Audio proof log: $log" }
if (Test-Path -LiteralPath (Join-Path $proof ("audio-guard-{0}.ok" -f $process.Id))) {
    throw "Windows retained the QA process's audio proof after exit. Audio proof log: $log"
}
