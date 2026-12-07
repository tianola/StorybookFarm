# Double-click launcher for Storybook Farm. Every launch rebuilds the Windows player and the
# Release server from the current working tree, so the game always opens the newest code.
# It then starts the server if no healthy one is running, opens the player at the main menu
# (no -autoJoin), and stops only the server it started once the game window closes.
# If a build fails, nothing is started: an old build is never opened in its place.
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$playDir    = $PSScriptRoot
$root       = Split-Path -Parent $playDir
$player     = Join-Path $playDir 'StorybookFarm.exe'
$unityExe   = 'C:\Program Files\Unity\Hub\Editor\6000.6.7f1\Editor\Unity.exe'
$clientDir  = Join-Path $root 'Client'
$serverDir  = Join-Path $root 'Server'
$serverDll  = Join-Path $root 'Server\bin\Release\net8.0\StorybookFarm.Server.dll'
$localData  = Join-Path $root 'LocalData'
$savePath   = Join-Path $localData 'farm.json'
$logDir     = Join-Path $localData 'play'
$buildLog   = Join-Path $playDir 'unity-build.log'
$url        = 'http://127.0.0.1:5274'
$stamp      = Get-Date -Format 'yyyyMMdd-HHmmss'

function Test-ServerHealthy {
    try {
        $response = Invoke-WebRequest -Uri ($url + '/health') -UseBasicParsing -TimeoutSec 1
        return ($response.StatusCode -ge 200 -and $response.StatusCode -lt 300)
    }
    catch { return $false }
}

function Quote-Arg {
    param([string]$Value)
    return '"' + $Value + '"'
}

function Build-Player {
    # Unity batch mode cannot open a project the editor already holds, so refuse early and say so.
    if (Get-Process -Name 'Unity' -ErrorAction SilentlyContinue) {
        throw 'The Unity editor is open. Close it, then double-click again: the game is rebuilt from the current code on every launch.'
    }
    if (-not (Test-Path -LiteralPath $unityExe)) { throw "Unity 6000.6.7f1 not found at $unityExe." }
    if (Get-Process -Name 'StorybookFarm' -ErrorAction SilentlyContinue) {
        throw 'Storybook Farm is already open. Close it first; the new build cannot replace a running player.'
    }
    Write-Host 'Building the Windows player from the current code (1-3 minutes)...'
    $arguments = @(
        '-batchmode', '-nographics', '-quit',
        '-projectPath', (Quote-Arg $clientDir),
        '-executeMethod', 'StorybookFarm.EditorBuild.StorybookBuild.BuildWindowsPlay',
        '-logFile', (Quote-Arg $buildLog)
    )
    $unity = Start-Process -FilePath $unityExe -ArgumentList $arguments -WindowStyle Hidden -PassThru
    $unity.WaitForExit()
    $logText = if (Test-Path -LiteralPath $buildLog) { [IO.File]::ReadAllText($buildLog) } else { '' }
    if ($logText -notmatch 'StorybookBuild\.Windows: succeeded') {
        throw "The player build failed. Nothing was started. Build log: $buildLog"
    }
    Write-Host 'Player build is fresh.'
}

function Build-Server {
    $dotnet = Get-Command 'dotnet.exe' -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $dotnet) { throw 'dotnet.exe was not found. Install the .NET 8 SDK or runtime first.' }
    Write-Host 'Building the server from the current code...'
    Push-Location $root
    try {
        & $dotnet.Source build $serverDir -c Release -v q --nologo | Out-Host
        if ($LASTEXITCODE -ne 0) { throw 'The server build failed. Nothing was started.' }
    }
    finally { Pop-Location }
    if (-not (Test-Path -LiteralPath $serverDll)) { throw "Server build did not produce $serverDll." }
    Write-Host 'Server build is fresh.'
    return $dotnet.Source
}

$server = $null
$exitCode = 0
try {
    Build-Player

    if (Test-ServerHealthy) {
        Write-Host "A server is already running on $url. Using it; it will be left running when the game closes. Close it and relaunch if you need the newest server code."
    }
    else {
        $dotnetPath = Build-Server
        $listeners = @(Get-NetTCPConnection -State Listen -LocalPort 5274 -ErrorAction SilentlyContinue)
        if ($listeners.Count -gt 0) {
            throw 'Port 5274 is used by something that is not the game server. Close it and try again.'
        }

        New-Item -ItemType Directory -Force -Path $logDir | Out-Null
        $stdout = Join-Path $logDir "server-$stamp.stdout.log"
        $stderr = Join-Path $logDir "server-$stamp.stderr.log"
        $serverArgs = @(
            (Quote-Arg $serverDll),
            '--urls', $url,
            ('"--Farm:SavePath=' + $savePath + '"')
        )
        Write-Host 'Starting the local server...'
        $server = Start-Process -FilePath $dotnetPath -ArgumentList $serverArgs `
            -WorkingDirectory $root -WindowStyle Hidden `
            -RedirectStandardOutput $stdout -RedirectStandardError $stderr -PassThru

        $ready = $false
        for ($i = 0; $i -lt 60; $i++) {
            Start-Sleep -Milliseconds 250
            if ($server.HasExited) { throw "The server stopped during startup. Logs: $stderr" }
            if (Test-ServerHealthy) { $ready = $true; break }
        }
        if (-not $ready) { throw "The server did not answer on $url/health within 15 seconds. Logs: $stderr" }
        Write-Host 'Server is ready.'
    }

    Write-Host 'Opening Storybook Farm...'
    $game = Start-Process -FilePath $player -WorkingDirectory $playDir -PassThru
    $game.WaitForExit()
}
catch {
    Write-Host ''
    Write-Host ('Could not start Storybook Farm: ' + $_.Exception.Message) -ForegroundColor Red
    $exitCode = 1
}
finally {
    if ($server -and -not $server.HasExited) {
        Write-Host 'Game closed. Stopping the local server.'
        try {
            $server.Kill()
            $server.WaitForExit(5000) | Out-Null
        }
        catch { Write-Host ('Could not stop the server automatically (PID ' + $server.Id + '): ' + $_.Exception.Message) }
    }
}
exit $exitCode
