param([string]$Take="probe", [int]$Height=720, [int]$Rate=60, [int]$Step=1, [string]$Filter='all',[switch]$Portrait)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath("$PSScriptRoot/../..")
Set-Location -LiteralPath $root
$lab=Join-Path $root 'Library/CoopTrailer'
$game=Join-Path $lab 'player'
$run=Join-Path $lab $Take
if ($Take -notmatch '^[A-Za-z][A-Za-z0-9_-]+$' -or (Test-Path -LiteralPath $run)){throw 'Choose a unique take name'}
$null=[IO.Directory]::CreateDirectory($run)
$base=Join-Path $root 'Library/CoopDec10/verified-assembly/runtime.rsp'
if(!(Test-Path -LiteralPath $base)){$base=Join-Path $root 'Library/Bee/artifacts/1900b0aPDev.dag/TCGCardCaos.rsp'}
$cred=Get-Content -LiteralPath "$game/CoopShopQA_Data/app.info" -Raw
if($cred -notmatch 'OddForge QA Lab' -or $cred -notmatch 'CoopShopTestQA'){throw 'Not the isolated QA player'}
$bot=[IO.File]::ReadAllText('Assets/Scripts/Coop/CoopBotShop.cs')
$bot=$bot.Replace('names[0] = string.IsNullOrWhiteSpace(name) ? Localization.Get("coop.local_player") : CoopSession.SingleLineName(name);','names[0] = CoopShopQaPlayer.Cast[0];').Replace('Localization.Format(LocalizationKeys.CoopBotNumber, i);','CoopShopQaPlayer.Cast[i];').Replace('Localization.Format(LocalizationKeys.CoopBotNumber, i + 1),','CoopShopQaPlayer.Cast[i + 1],')
[IO.File]::WriteAllText("$run/CoopBotShop.cs",$bot)
$qa=[IO.File]::ReadAllText('Assets/Scripts/Coop/CoopShopQaPlayer.cs')
$qa=$qa.Replace('if (mode == "background")','if (mode == "shoot") yield return Shoot(); else if (mode == "background")')
[IO.File]::WriteAllText("$run/CoopShopQaPlayer.cs",$qa)
$lines=@(Get-Content -LiteralPath $base | Where-Object {$_ -notmatch '^([-/]out:|[-/]refout:|[-/]analyzer:|[-/]additionalfile:|".*Coop(BotShop|ShopQaPlayer)\.cs")'})
if($Portrait -and $Filter -eq 'pack'){
  # Private QA copy only. Show all five cards in two rows inside a phone frame.
  $seq=[IO.File]::ReadAllText('Assets/Scripts/Cards/PackOpenSequence.cs')
  $seq=$seq.Replace('RevealCardSpacingFactor * Mathf.Max(0, cardCount - 1)','RevealCardSpacingFactor * 2')
  $seq=$seq.Replace('new Vector3(targetX, rowBaseY, 0f)','new Vector3((i < 2 ? i - .5f : i - 3f) * cardSpacing, (i < 2 ? 1.08f : -1.20f) * halfHeight, 0f)')
  if(!$seq.Contains('1.08f : -1.20f')){throw 'Reveal layout patch is stale'}
  [IO.File]::WriteAllText("$run/PackOpenSequence.cs",$seq)
  $lines=@($lines|Where-Object {$_ -notmatch 'PackOpenSequence\.cs"'})
  $lines+=('"'+$run+'/PackOpenSequence.cs"')
}
$lines+='-define:TCG_SILENT_QA','-define:TCG_COOP_SIMULATION',('-out:"'+$run+'/TCGCardCaos.dll"'),('"'+$run+'/CoopBotShop.cs"'),('"'+$run+'/CoopShopQaPlayer.cs"')
foreach($f in (Get-ChildItem -LiteralPath $PSScriptRoot -File -Filter '*.cs')){$lines+='"'+$f.FullName+'"'}
[IO.File]::WriteAllLines("$run/shoot.rsp",$lines)
$sdk='C:/Program Files/Unity/Hub/Editor/6000.6.10f1/Editor/Data/DotNetSdk'
& "$sdk/dotnet.exe" "$sdk/sdk/8.0.318/Roslyn/bincore/csc.dll" ('@'+$run+'/shoot.rsp') > "$run/compile.log"
if($LASTEXITCODE){Get-Content "$run/compile.log" -Tail 18; throw 'Compilation stopped'}
[IO.File]::Copy("$run/TCGCardCaos.dll","$game/CoopShopQA_Data/Managed/TCGCardCaos.dll",$true)
[IO.File]::Copy("$run/TCGCardCaos.pdb","$game/CoopShopQA_Data/Managed/TCGCardCaos.pdb",$true)
$w=[int]($Height*16/9)
$a=@('-force-d3d11','-screen-width',"$w",'-screen-height',"$Height",'-screen-fullscreen','0','-coop-qa-case','shoot','-coop-qa-peer','1','-coop-qa-dir',$run,'-logFile',"$run/engine.log",'-tr-pixels',"$Height",'-tr-rate',"$Rate",'-tr-step',"$Step",'-tr-filter',$Filter)
if($Portrait){$a[2]='720';$a[4]='1280';$a+='-tr-portrait','yes'}
$p=& ./Tools/Start-MutedUnityQA.ps1 -QAPlayer "$game/CoopShopQA.exe" -ProofDirectory $run -PlayerArguments $a -PassThru
try{
  if(!$p.WaitForExit(1800000)){throw 'Timeout'}
  Get-Content "$run/events-1.txt" -Tail 14
  if(Test-Path -LiteralPath "$run/fail-1"){Get-Content "$run/fail-1";throw 'Capture failed'}
  if($p.ExitCode -ne 0 -or !(Test-Path -LiteralPath "$run/pass-1")){throw "Capture ended ($($p.ExitCode))"}
} finally {if(!$p.HasExited){$p.Kill();$p.WaitForExit()};$p.Dispose()}
