# Live check of a ticking server against the new beasts, over the same HTTP API the client uses.
# It owns a scratch server on its own port (never 5274), a fresh save in a temp folder, and does
# nothing to a listener it did not start. The Meadow ram is the subject: it must announce a charge,
# a player who steps out of the announced lane must stay unhurt, and one who stands in it must be
# hit for the style's damage. A JSON report is written under Artifacts/beasts-live.
#
# Usage: powershell -NoProfile -File Tools/beasts-live.ps1 [-ServerDll <path>] [-Port 5391]
param(
    [string]$ServerDll = '',
    [int]$Port = 5391
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dll = if ($ServerDll) { $ServerDll } else { Join-Path $root 'Server\bin\Debug\net8.0\StorybookFarm.Server.dll' }
$url = "http://127.0.0.1:$Port"
$dir = Join-Path $root ('Artifacts\beasts-live\run-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Force -Path $dir | Out-Null
$checks = New-Object System.Collections.ArrayList
$script:token = ''

function Check([string]$Name, [bool]$Ok, [string]$Detail = '') {
    [void]$checks.Add([ordered]@{ name = $Name; ok = $Ok; detail = $Detail })
    Write-Host ("{0} {1} {2}" -f ($(if ($Ok) { 'PASS' } else { 'FAIL' })), $Name, $Detail)
}
function Api([string]$Method, [string]$Path, $Body = $null) {
    $headers = @{}
    if ($script:token) { $headers['Authorization'] = 'Bearer ' + $script:token }
    $request = @{ Uri = $url + $Path; Method = $Method; Headers = $headers; UseBasicParsing = $true; TimeoutSec = 20 }
    if ($null -ne $Body) { $request['Body'] = ($Body | ConvertTo-Json -Compress -Depth 8); $request['ContentType'] = 'application/json' }
    return (Invoke-WebRequest @request).Content | ConvertFrom-Json
}
function Snapshot { Api 'Get' '/api/farm' }
function Me($farm) { @($farm.players) | Where-Object { $_.name -eq 'Beast Ada' } | Select-Object -First 1 }
function Ram($farm) { @($farm.enemies) | Where-Object { $_.id -eq 11 } | Select-Object -First 1 }
function Step([double]$X, [double]$Z) {
    $length = [Math]::Sqrt($X * $X + $Z * $Z)
    if ($length -gt 0.001) { Api 'Post' '/api/move' ([ordered]@{ x = $X / $length; z = $Z / $length }) | Out-Null }
}
function WalkTo([double]$X, [double]$Z, [int]$Seconds = 150) {
    $deadline = (Get-Date).AddSeconds($Seconds)
    while ((Get-Date) -lt $deadline) {
        $me = Me (Snapshot)
        $dx = $X - [double]$me.x; $dz = $Z - [double]$me.z
        if ([Math]::Sqrt($dx * $dx + $dz * $dz) -lt 0.4) { return }
        Step $dx $dz
        Start-Sleep -Milliseconds 100
    }
    throw "did not reach $X,$Z"
}

if (Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue) {
    throw "Port $Port is in use; refusing to touch a listener this script did not start."
}
$server = Start-Process -FilePath 'dotnet' -ArgumentList @($dll, '--urls', $url,
    ('--Farm:SavePath=' + (Join-Path $dir 'farm.json'))) -WorkingDirectory $root -WindowStyle Hidden -PassThru `
    -RedirectStandardOutput (Join-Path $dir 'server.log') -RedirectStandardError (Join-Path $dir 'server.err.log')
try {
    $up = $false
    for ($i = 0; $i -lt 100 -and -not $up; $i++) {
        try { Invoke-WebRequest -Uri "$url/health" -UseBasicParsing -TimeoutSec 2 | Out-Null; $up = $true } catch { Start-Sleep -Milliseconds 250 }
    }
    if (-not $up) { throw 'server did not answer /health' }
    $join = Api 'Post' '/api/join' ([ordered]@{ name = 'Beast Ada'; contentHash = ''; claim = 'beasts-live'; wantsCatalog = $false })
    $script:token = $join.token

    $post = Ram (Snapshot)
    Check 'the ram is on the wire as a ram' ($post.kind -eq 'ram' -and $post.name -eq 'Meadow ram') "kind=$($post.kind) name=$($post.name)"
    $hx = [double]$post.x; $hz = [double]$post.z
    # In front of the ram: it grazes facing the village, so this is where it notices a visitor.
    $vx = 0 - $hx; $vz = 34 - $hz; $vl = [Math]::Sqrt($vx * $vx + $vz * $vz)
    $fx = $vx / $vl; $fz = $vz / $vl
    # A wide route from the village side keeps clear of the boar and the matriarch.
    WalkTo ($hx + $fx * 30) ($hz + $fz * 30)
    $before = [int](Me (Snapshot)).health

    foreach ($round in 'dodge', 'stand') {
        $seen = $null
        $deadline = (Get-Date).AddSeconds(40)
        while ((Get-Date) -lt $deadline -and -not $seen) {
            $farm = Snapshot
            $ram = Ram $farm; $me = Me $farm
            if ($ram.attackKind -eq 'charge' -and [long]$ram.attackAtUnixMs -gt 0) { $seen = $ram; break }
            # Step in until it notices, then hold still so the aim is where we stand.
            $dx = $ram.x - $me.x; $dz = $ram.z - $me.z; $d = [Math]::Sqrt($dx * $dx + $dz * $dz)
            if ($d -gt 6) { Step $dx $dz }
            Start-Sleep -Milliseconds 50
        }
        Check "[$round] the ram announced a charge" ($null -ne $seen) ''
        if (-not $seen) { break }
        $lx = [double]$seen.aimX - [double]$seen.x; $lz = [double]$seen.aimZ - [double]$seen.z
        Check "[$round] the aim and lane length came over the wire" (([Math]::Abs($lx) + [Math]::Abs($lz)) -gt 0.1 -and [double]$seen.attackLength -eq 7) "aim=$($seen.aimX),$($seen.aimZ) length=$($seen.attackLength)"
        if ($round -eq 'dodge') {
            # Leave the lane sideways, at right angles to it, for about a second.
            $ll = [Math]::Sqrt($lx * $lx + $lz * $lz)
            $end = (Get-Date).AddMilliseconds(1300)
            while ((Get-Date) -lt $end) { Step (-$lz / $ll) ($lx / $ll); Start-Sleep -Milliseconds 80 }
        }
        # Wait for the wind-up to resolve (the beast clears its pending attack when it lands).
        $resolved = $false
        $wait = (Get-Date).AddSeconds(4)
        while ((Get-Date) -lt $wait) {
            Start-Sleep -Milliseconds 100
            if ([long](Ram (Snapshot)).attackAtUnixMs -eq 0) { $resolved = $true; break }
        }
        $after = [int](Me (Snapshot)).health
        Check "[$round] the wind-up resolved" $resolved ''
        if ($round -eq 'dodge') { Check '[dodge] stepping out of the lane cost no health' ($after -eq $before) "before=$before after=$after" }
        else { Check '[stand] staying in the lane cost health' ($after -lt $before) "before=$before after=$after" }
        $before = $after
        # The beast ends a charge at the far end of its lane, so let it walk back before round two.
        Start-Sleep -Milliseconds 1500
    }
}
finally {
    if ($server -and -not $server.HasExited) { Stop-Process -Id $server.Id -Force }
    $failed = @($checks | Where-Object { -not $_.ok }).Count
    ([ordered]@{ port = $Port; checks = $checks; failed = $failed } | ConvertTo-Json -Depth 6) |
        Set-Content -Path (Join-Path $dir 'result.json') -Encoding utf8
    Write-Host "report: $dir\result.json ($failed failed)"
}
