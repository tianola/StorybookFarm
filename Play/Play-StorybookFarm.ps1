# Double-click launcher for the Windows player. Starts the local server if it is not already
# running, opens the player at the main menu (no -autoJoin), and stops the server it started
# once the game window closes. A server that was already running is left alone.
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$playDir    = $PSScriptRoot
$root       = Split-Path -Parent $playDir
$player     = Join-Path $playDir 'StorybookFarm.exe'
$serverDll  = Join-Path $root 'Server\bin\Release\net8.0\StorybookFarm.Server.dll'
$localData  = Join-Path $root 'LocalData'
$savePath   = Join-Path $localData 'farm.json'
$logDir     = Join-Path $localData 'play'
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

$server = $null
$exitCode = 0
try {
    if (-not (Test-Path -LiteralPath $player)) {
        throw "Player not found: $player. Rebuild it with HANDOFF.md section 'Build the Windows player'."
    }

    if (Test-ServerHealthy) {
        Write-Host "A server is already running on $url. Using it; it will be left running when the game closes."
    }
    else {
        if (-not (Test-Path -LiteralPath $serverDll)) {
            throw "Server not found: $serverDll. Build it once with: dotnet build Server -c Release"
        }
        $dotnet = Get-Command 'dotnet.exe' -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
        if (-not $dotnet) { throw 'dotnet.exe was not found. Install the .NET 8 runtime first.' }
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
        $server = Start-Process -FilePath $dotnet.Source -ArgumentList $serverArgs `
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
