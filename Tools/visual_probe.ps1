# QuestSaber: renders stage images in the editor (Assets/Editor/VisualProbe.cs) -> Logs\VisualProbe\<env>\*.png
# Started by the watcher (_agent\probe.request, content = optional env list, e.g. "DefaultEnvironment,KDAEnvironment").
# Needs a real GPU (no -nographics). Waits for Unity itself only.
param([string]$Envs = '')
$ErrorActionPreference = 'Stop'
$Unity   = 'Y:\Unity\6000.6.5f1\Editor\Unity.exe'
$Project = Split-Path -Parent $PSScriptRoot
$LogDir  = Join-Path $Project '_buildlogs'
New-Item -ItemType Directory -Force -Path $LogDir | Out-Null
$log = Join-Path $LogDir ("probe-" + (Get-Date -Format 'yyyyMMdd-HHmmss') + ".log")
$out = Join-Path $Project 'Logs\VisualProbe'
if (Test-Path -LiteralPath $out) { Remove-Item -LiteralPath $out -Recurse -Force }
if ((Get-Process -Name Unity -ErrorAction SilentlyContinue) -and (Test-Path -LiteralPath (Join-Path $Project 'Temp\UnityLockfile'))) {
  Write-Host "ABBRUCH: Unity hat das Projekt offen."
  exit 2
}
$uargs = @('-batchmode','-quit','-projectPath', $Project,
           '-executeMethod','QuestSaber.EditorTools.VisualProbe.Run','-logFile', $log)
if ($Envs.Trim() -ne '') { $uargs += @('-probeEnv', $Envs.Trim()) }
Write-Host "Bild-Check startet, Log: $log"
$p = Start-Process -FilePath $Unity -ArgumentList $uargs -PassThru
$null = $p.Handle
$p.WaitForExit()
Write-Host "Unity-Exitcode: $($p.ExitCode)"
exit $p.ExitCode
