@echo off
setlocal DisableDelayedExpansion
rem Local DEVELOPMENT launcher only; no builds, installs or policy changes.
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -File "%~dp0Start-StorybookFarm.ps1"
set "LaunchExitCode=%ERRORLEVEL%"
if not "%LaunchExitCode%"=="0" (
    echo StorybookFarm development launch failed. See the error above and LocalData launcher logs.
    pause
)
exit /b %LaunchExitCode%
