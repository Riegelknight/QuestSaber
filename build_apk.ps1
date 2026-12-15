# QuestSaber: headless Unity build (no editor UI) -> Builds\QuestSaber-<version>.apk
# Run: powershell -ExecutionPolicy Bypass -File "Y:\Unity\QuestSaber\build_apk.ps1"
# Started by the watcher (Y:\Unity\WAECHTER.bat). Set $env:QUESTSABER_NO_PUSH = '1' to only build (no copy to the headset).

$ErrorActionPreference = 'Stop'
$Unity   = 'Y:\Unity\6000.6.5f1\Editor\Unity.exe'
$Project = $PSScriptRoot
$LogDir  = Join-Path $Project '_buildlogs'
New-Item -ItemType Directory -Force -Path $LogDir | Out-Null
# only the newest 10 build logs are kept
Get-ChildItem -Path $LogDir -Filter 'build-*.log' -File -ErrorAction SilentlyContinue |
  Sort-Object LastWriteTime -Descending | Select-Object -Skip 10 | Remove-Item -Force -ErrorAction SilentlyContinue
$stamp   = Get-Date -Format 'yyyyMMdd-HHmmss'
$log     = Join-Path $LogDir "build-$stamp.log"

if (-not (Test-Path -LiteralPath $Unity)) {
  Write-Host "Unity nicht gefunden: $Unity"
  exit 3
}

# 1) An open editor on THIS project holds the project lock: ask it to close gracefully.
$lock = Join-Path $Project 'Temp\UnityLockfile'
$running = Get-Process -Name Unity -ErrorAction SilentlyContinue
if ($running -and (Test-Path -LiteralPath $lock)) {
  Write-Host "Unity hat das Projekt offen. Bitte Editor schliessen bzw. Speichern bestaetigen ..."
  $running | ForEach-Object { [void]$_.CloseMainWindow() }
  $waited = 0
  while ((Test-Path -LiteralPath $lock) -and (Get-Process -Name Unity -ErrorAction SilentlyContinue) -and $waited -lt 120) {
    Start-Sleep -Seconds 5; $waited += 5
  }
  if ((Get-Process -Name Unity -ErrorAction SilentlyContinue) -and (Test-Path -LiteralPath $lock)) {
    Write-Host "ABBRUCH: Unity ist noch offen. Bitte schliessen und erneut bauen."
    exit 2
  }
}

# 2) Headless build through the project's build entry point
$uargs = @('-batchmode','-quit','-buildTarget','Android',
           '-projectPath', $Project,
           '-executeMethod','QuestSaber.EditorTools.BuildAndroid.PerformBuild',
           '-logFile', $log)
Write-Host "Starte Build, Log: $log"
# Wait for Unity itself only: -Wait would also wait for helper processes Unity leaves running
# (the Unity 2022 licensing client stays alive), and the watcher hung after a finished build.
$p = Start-Process -FilePath $Unity -ArgumentList $uargs -PassThru
$null = $p.Handle   # keeps the process handle so ExitCode is readable after the exit
$p.WaitForExit()
Write-Host "Unity-Exitcode: $($p.ExitCode)"

# 3) Result: the APK in Builds\
$apk = Get-ChildItem -Path (Join-Path $Project 'Builds') -Filter 'QuestSaber-*.apk' -File -ErrorAction SilentlyContinue |
       Sort-Object LastWriteTime -Descending | Select-Object -First 1
if ($p.ExitCode -eq 0 -and $apk) {
  Write-Host "OK: $($apk.FullName)"
} else {
  Write-Host "FEHLER: siehe Log $log"
  Select-String -LiteralPath $log -Pattern 'error CS|\[Build\]|\[MrSaber\]' | Select-Object -Last 20 | ForEach-Object { Write-Host $_.Line }
}
exit $p.ExitCode
