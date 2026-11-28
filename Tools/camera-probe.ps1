# Camera probe runner: offline and networked passes of the scripted gameplay camera run.
# Owns the local server it starts, and never kills a process it did not create.
# Usage:  powershell -NoProfile -File Tools/camera-probe.ps1 [-SkipOffline]
param(
    [switch]$SkipOffline,
    [int]$ProbeSeconds = 40,
    [string]$Url = 'http://127.0.0.1:5274'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root 'Artifacts\Windows\StorybookFarm.exe'
$dll = Join-Path $root 'Server\bin\Debug\net8.0\StorybookFarm.Server.dll'
$dataDir = Join-Path $root 'Artifacts\probe-server'
$logDir = Join-Path $root 'Artifacts'

function Wait-Health([int]$seconds) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) {
        try {
            $request = [Net.HttpWebRequest]::Create("$Url/health")
            $request.Timeout = 1000
            $response = $request.GetResponse()
            $ok = [int]$response.StatusCode -ge 200 -and [int]$response.StatusCode -lt 300
            $response.Close()
            if ($ok) { return }
        } catch { }
        Start-Sleep -Milliseconds 250
    }
    throw "Server /health did not answer within $seconds s."
}

function Run-Probe([string]$mode, [string]$extraArg, [string]$dirName) {
    $dir = Join-Path $root "Artifacts\$dirName"
    $log = Join-Path $logDir "player-probe-$mode.log"
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    if (Test-Path $log) { Remove-Item $log -Force }
    $launchArgs = @($extraArg, '-cameraProbeDir', $dir, '-logFile', $log,
        '-screen-width', '1280', '-screen-height', '720')
    $process = Start-Process -FilePath $exe -ArgumentList $launchArgs -WorkingDirectory $root -PassThru
    Start-Sleep -Seconds $ProbeSeconds
    if (-not $process.HasExited) { Stop-Process -Id $process.Id -Force }
    Start-Sleep -Seconds 2
    $line = Select-String -Path $log -Pattern '\[StorybookFarm.CameraProbe\]' | Select-Object -Last 1
    if (-not $line) { throw "Probe ($mode) produced no summary; see $log" }
    Write-Host $line.Line
}

if (-not $SkipOffline) { Run-Probe 'offline' '-cameraProbe' 'gameplay-probe-offline' }

if (Get-NetTCPConnection -LocalPort ([Uri]$Url).Port -State Listen -ErrorAction SilentlyContinue) {
    throw "Port $(([Uri]$Url).Port) is already in use; refusing to touch a listener this script did not start."
}
New-Item -ItemType Directory -Force -Path $dataDir | Out-Null
$server = Start-Process -FilePath 'dotnet' -PassThru -WorkingDirectory $root `
    -ArgumentList @($dll, '--urls', $Url, "--Farm:SavePath=$(Join-Path $dataDir 'farm.json')", '--Farm:ProbeVehicle=bicycle,car')
try {
    Wait-Health 20
    Run-Probe 'networked' '-cameraProbeNet' 'gameplay-probe-networked'
}
finally {
    if ($server -and -not $server.HasExited) { Stop-Process -Id $server.Id -Force }
    # dotnet may host the server in a child process; only the tree this script started is stopped.
    Get-Process -Name 'StorybookFarm.Server' -ErrorAction SilentlyContinue |
        Where-Object { $_.StartTime -ge $server.StartTime } |
        Stop-Process -Force -ErrorAction SilentlyContinue
}
Write-Host "Camera probe runs complete: Artifacts\gameplay-probe-offline, Artifacts\gameplay-probe-networked."
