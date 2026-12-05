# Creates a "Storybook Farm" shortcut on the current user's Desktop that runs Play-StorybookFarm.cmd.
# Run once (or again after moving the folder): right-click > Run with PowerShell, or
# powershell -NoProfile -ExecutionPolicy Bypass -File Play\Create-Desktop-Shortcut.ps1
$ErrorActionPreference = 'Stop'

$playDir = $PSScriptRoot
$target  = Join-Path $playDir 'Play-StorybookFarm.cmd'
$icon    = Join-Path $playDir 'StorybookFarm.exe'
$desktop = [Environment]::GetFolderPath('Desktop')
$lnkPath = Join-Path $desktop 'Storybook Farm.lnk'

if (-not (Test-Path -LiteralPath $target)) { throw "Launcher not found: $target" }

$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($lnkPath)
$shortcut.TargetPath = $target
$shortcut.WorkingDirectory = $playDir
$shortcut.WindowStyle = 1   # normal: the console shows server status and any startup error
$shortcut.Description = 'Play Storybook Farm'
if (Test-Path -LiteralPath $icon) { $shortcut.IconLocation = $icon + ',0' }
$shortcut.Save()

Write-Host "Desktop shortcut created: $lnkPath"
