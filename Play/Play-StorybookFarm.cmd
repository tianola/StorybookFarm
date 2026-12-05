@echo off
rem Double-click to play Storybook Farm. Starts the local server if needed, opens the game
rem at the main menu, and stops the server again when the game closes.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Play-StorybookFarm.ps1"
if errorlevel 1 (
    echo.
    pause
)
