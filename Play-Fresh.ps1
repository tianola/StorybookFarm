# Rebuild the Windows player from the current source, then launch the game with the normal launcher.
# If the Unity editor has the project open it cannot build in the background; the last build is launched instead.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$unity = 'C:\Program Files\Unity\Hub\Editor\6000.6.7f1\Editor\Unity.exe'
$log = Join-Path $root 'LocalData\fresh-build.log'
New-Item -ItemType Directory -Force (Split-Path $log) | Out-Null
$editorOpen = @(Get-CimInstance Win32_Process -Filter "Name='Unity.exe'" | Where-Object { $_.CommandLine -notmatch '-batchmode' }).Count -gt 0
if ($editorOpen) {
    Write-Host 'Unity editor is open: launching the last build. Close the editor to get a fresh one.'
} elseif (-not (Test-Path $unity)) {
    Write-Host 'Unity 6000.6.7f1 not found: launching the last build.'
} else {
    Write-Host 'Building the fresh player (about a minute)...'
    $p = Start-Process $unity -ArgumentList '-batchmode','-nographics','-quit','-projectPath',"`"$root\Client`"",'-executeMethod','StorybookFarm.EditorBuild.StorybookBuild.BuildWindows','-logFile',"`"$log`"" -Wait -PassThru
    if ($p.ExitCode -ne 0) { Write-Host "Build failed (exit $($p.ExitCode)); see $log. Launching the last build." }
}
& (Join-Path $root 'Play-StorybookFarm.cmd')
