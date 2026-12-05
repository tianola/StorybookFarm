# Load and soak harness (M9 item 2): four fake players walk, poll and commit against one server
# for a stretch of game time while the harness samples the server process memory, the save file
# and the session census, and rotates one player at a time through an idle prune and a rejoin.
#
# One game hour is 60 wall seconds (WorldClock.DaySeconds = 1440), so the default 4 game hours
# take about 4 minutes and fit a CI gate. The real-time soak is opt-in:
#   powershell -NoProfile -File Tools/soak.ps1                  # 4 game hours, ~4 min
#   powershell -NoProfile -File Tools/soak.ps1 -WallHours 4     # 4 real hours (or Tools/soak-4h.ps1)
#
# Like Tools/scenarios.ps1 it owns the server it starts, refuses a port it did not open, drives the
# real HTTP API and leaves Artifacts/soak/run-<id>/ (samples.csv, summary.json, server logs).
param(
    [double]$GameHours = 4,
    # Overrides GameHours with a wall-clock length. 4 means four real hours.
    [double]$WallHours = 0,
    [string]$Url = 'http://127.0.0.1:5298',
    # Seconds between memory/save samples. 0 picks 5 s for short runs and 60 s for long ones.
    [int]$SampleSeconds = 0,
    # Seconds between rest cycles (one player goes quiet past the 120 s idle window, is pruned,
    # then rejoins). 0 picks one cycle for a short run and one every 20 minutes for a long one.
    [int]$RestEverySeconds = 0,
    [int]$HeapLimitMB = 0,
    [string]$ServerDll = ''
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dll = if ($ServerDll) { $ServerDll } else { Join-Path $root 'Server\bin\Debug\net8.0\StorybookFarm.Server.dll' }
if (-not (Test-Path -LiteralPath $dll)) { throw "Server build not found at $dll. Run 'dotnet build Server' first." }

$windowSeconds = if ($WallHours -gt 0) { [int]($WallHours * 3600) } else { [int]($GameHours * 60) }
$long = $windowSeconds -gt 1800
if ($SampleSeconds -le 0) { $SampleSeconds = if ($long) { 60 } else { 5 } }
if ($RestEverySeconds -le 0) { $RestEverySeconds = if ($long) { 1200 } else { $windowSeconds } }
$idleSeconds = 120
$restSeconds = $idleSeconds + 10

$runDir = Join-Path $root ('Artifacts\soak\run-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Force -Path $runDir | Out-Null
$savePath = Join-Path $runDir 'farm.json'
$checks = New-Object System.Collections.ArrayList
$failed = New-Object System.Collections.ArrayList
function Check([string]$Name, [bool]$Ok, [string]$Detail = '') {
    [void]$checks.Add([ordered]@{ name = $Name; ok = $Ok; detail = $Detail })
    if (-not $Ok) { [void]$failed.Add($Name) }
    Write-Host ('{0} {1} {2}' -f $(if ($Ok) { 'PASS' } else { 'FAIL' }), $Name, $Detail)
}

function Invoke-Api([string]$Method, [string]$Path, [string]$Token = '', $Body = $null) {
    $request = @{ Uri = $Url + $Path; Method = $Method; UseBasicParsing = $true; TimeoutSec = 20; Headers = @{} }
    if ($Token) { $request.Headers['Authorization'] = 'Bearer ' + $Token }
    if ($null -ne $Body) {
        $request['Body'] = ($Body | ConvertTo-Json -Compress -Depth 8)
        $request['ContentType'] = 'application/json'
    }
    for ($attempt = 0; $attempt -lt 3; $attempt++) {
        $status = 0; $json = $null
        try {
            $response = Invoke-WebRequest @request
            $status = [int]$response.StatusCode
            if ($response.Content) { try { $json = $response.Content | ConvertFrom-Json } catch { } }
        }
        catch {
            if (-not $_.Exception.Response) { throw }
            try { $status = [int]$_.Exception.Response.StatusCode } catch { $status = 0 }
        }
        # A 429 asks the client to slow down; it is not a failure.
        if ($status -ne 429) { return [pscustomobject]@{ Status = $status; Body = $json } }
        Start-Sleep -Milliseconds 300
    }
    return [pscustomobject]@{ Status = 429; Body = $null }
}

function Join-Farmer([string]$Name, [string]$Claim) {
    $reply = Invoke-Api 'Post' '/api/join' '' ([ordered]@{ name = $Name; contentHash = ''; claim = $Claim; wantsCatalog = $false })
    if ($reply.Status -ne 200) { throw "join $Name failed with $($reply.Status)" }
    return $reply.Body.token
}

function File-Bytes([string]$Path) { if (Test-Path -LiteralPath $Path) { (Get-Item -LiteralPath $Path).Length } else { 0 } }

$port = ([Uri]$Url).Port
if (Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue) {
    throw "Port $port is already in use; refusing to touch a listener this script did not start."
}
if ($HeapLimitMB -gt 0) { $env:DOTNET_GCHeapHardLimit = '0x{0:X}' -f ([int64]$HeapLimitMB * 1MB) }
$server = Start-Process -FilePath 'dotnet' -WorkingDirectory $root -WindowStyle Hidden -PassThru `
    -ArgumentList @($dll, '--urls', $Url, ('--Farm:SavePath=' + $savePath), '--Farm:GrowSeconds', '1') `
    -RedirectStandardOutput (Join-Path $runDir 'server.log') -RedirectStandardError (Join-Path $runDir 'server.err.log')

$samples = New-Object System.Collections.ArrayList
$rests = New-Object System.Collections.ArrayList
$counts = @{ moves = 0; polls = 0; actions = 0; failures = 0; ticks = 0 }
$summary = $null
try {
    $healthy = $false
    for ($i = 0; $i -lt 100 -and -not $healthy; $i++) {
        try { $healthy = (Invoke-WebRequest -Uri ($Url + '/health') -UseBasicParsing -TimeoutSec 2).StatusCode -eq 200 } catch { Start-Sleep -Milliseconds 250 }
    }
    if (-not $healthy) { throw "Server /health did not answer; see $runDir\server.err.log" }

    $names = @('Load Ada', 'Load Bram', 'Load Cass', 'Load Dora')
    $claims = @(0..3 | ForEach-Object { 'soak-load-' + $_ })
    $tokens = @(0..3 | ForEach-Object { Join-Farmer $names[$_] $claims[$_] })
    # Each player walks a 12 m square around where it spawned; a corner it cannot reach in 20 s
    # (a fence, a pond) is skipped, so a blocked route never stalls the load.
    $opening = (Invoke-Api 'Get' '/api/farm' $tokens[0]).Body
    $routes = @(0..3 | ForEach-Object {
        $who = $names[$_]
        $me = @($opening.players) | Where-Object { $_.name -eq $who } | Select-Object -First 1
        $cx = [double]$me.x; $cz = [double]$me.z
        [pscustomobject]@{ Points = @(@(($cx + 6), $cz), @(($cx + 6), ($cz + 6)), @($cx, ($cz + 6)), @($cx, $cz)); Next = 0; Since = (Get-Date) }
    })
    Check 'four players joined the valley' (@($opening.players).Count -eq 4) "players=$(@($opening.players).Count)"

    $start = Get-Date
    $deadline = $start.AddSeconds($windowSeconds)
    $nextSample = $start
    $nextRest = $start.AddSeconds([Math]::Min(30, $windowSeconds))
    $resting = -1; $restUntil = $null; $restIndex = 0
    $positions = @{}

    while ((Get-Date) -lt $deadline) {
        $counts.ticks++
        for ($i = 0; $i -lt 4; $i++) {
            if ($i -eq $resting) { continue }
            $poll = Invoke-Api 'Get' '/api/farm' $tokens[$i]
            if ($poll.Status -ne 200) { $counts.failures++; continue }
            $counts.polls++
            $me = @($poll.Body.players) | Where-Object { $_.name -eq $names[$i] } | Select-Object -First 1
            if (-not $me) { $counts.failures++; continue }
            $route = $routes[$i]
            $target = $route.Points[$route.Next]
            $dx = $target[0] - [double]$me.x; $dz = $target[1] - [double]$me.z
            $distance = [Math]::Sqrt($dx * $dx + $dz * $dz)
            if ($distance -lt 0.5 -or ((Get-Date) - $route.Since).TotalSeconds -gt 20) {
                $route.Next = ($route.Next + 1) % 4; $route.Since = Get-Date; continue
            }
            $move = Invoke-Api 'Post' '/api/move' $tokens[$i] ([ordered]@{ x = $dx / $distance; z = $dz / $distance })
            if ($move.Status -eq 200) { $counts.moves++ } else { $counts.failures++ }
        }
        if ($counts.ticks % 3 -eq 0) {
            $actor = $counts.ticks % 4
            if ($actor -ne $resting) {
                $act = Invoke-Api 'Post' '/api/action' $tokens[$actor] ([ordered]@{ commandId = [Guid]::NewGuid().ToString(); action = 'ping' })
                if ($act.Status -eq 200) { $counts.actions++ } else { $counts.failures++ }
            }
        }

        # Rest cycle: one player stops sending anything; the other three keep the world hot, so the
        # prune runs on somebody else's request. Then the census must show three, the rejoin must
        # land on the same claim, and the valley must be back to four.
        $now = Get-Date
        if ($resting -lt 0 -and $now -ge $nextRest -and $now.AddSeconds($restSeconds + 15) -lt $deadline) {
            $resting = $restIndex % 4; $restIndex++
            $restUntil = $now.AddSeconds($restSeconds)
            $nextRest = $now.AddSeconds($RestEverySeconds)
        }
        elseif ($resting -ge 0 -and $now -ge $restUntil) {
            $other = ($resting + 1) % 4
            $census = @((Invoke-Api 'Get' '/api/farm' $tokens[$other]).Body.players)
            $pruned = ($census.Count -eq 3) -and (@($census | Where-Object { $_.name -eq $names[$resting] }).Count -eq 0)
            $tokens[$resting] = Join-Farmer $names[$resting] $claims[$resting]
            $refill = @((Invoke-Api 'Get' '/api/farm' $tokens[$resting]).Body.players)
            [void]$rests.Add([ordered]@{
                player = $names[$resting]; atSeconds = [Math]::Round(($now - $start).TotalSeconds)
                prunedCensus = $census.Count; pruned = $pruned; refilledCensus = $refill.Count
                rejoined = ($refill.Count -eq 4)
            })
            $resting = -1
        }

        if ($now -ge $nextSample) {
            $server.Refresh()
            $diag = (Invoke-Api 'Get' '/diagnostics').Body
            $players = if ($opening) { @((Invoke-Api 'Get' '/api/farm' $tokens[($resting + 1) % 4]).Body.players).Count } else { 0 }
            [void]$samples.Add([pscustomobject][ordered]@{
                wallSeconds = [Math]::Round(($now - $start).TotalSeconds, 1)
                gameHours = [Math]::Round(($now - $start).TotalSeconds / 60.0, 3)
                workingSetMB = [Math]::Round($server.WorkingSet64 / 1MB, 1)
                privateMB = [Math]::Round($server.PrivateMemorySize64 / 1MB, 1)
                handles = $server.HandleCount
                threads = $server.Threads.Count
                saveBytes = File-Bytes $savePath
                backupBytes = File-Bytes ($savePath + '.bak')
                players = $players
                requests = [long]$diag.requests
                saves = [long]$diag.save.total
                requestP95Ms = [double]$diag.latency.p95Ms
                tickP95Ms = [double]$diag.tick.p95Ms
            })
            $nextSample = $now.AddSeconds($SampleSeconds)
        }
        Start-Sleep -Milliseconds 120
    }
    $summary = (Invoke-Api 'Get' '/diagnostics').Body
}
finally {
    if ($server -and -not $server.HasExited) { Stop-Process -Id $server.Id -Force }
    $samples | Export-Csv -NoTypeInformation -Path (Join-Path $runDir 'samples.csv')
}

# ---- verdict --------------------------------------------------------------------------------
$first = $samples[0]; $last = $samples[$samples.Count - 1]
# Warm baseline: the peak working set over the second tenth of the run, after JIT, content build
# and the first saves. Growth is judged against it, not against a cold process.
$warm = @($samples | Where-Object { $_.wallSeconds -ge $windowSeconds * 0.1 -and $_.wallSeconds -le $windowSeconds * 0.2 })
if ($warm.Count -eq 0) { $warm = @($samples[[Math]::Min(1, $samples.Count - 1)]) }
$baselineMB = ($warm | Measure-Object workingSetMB -Maximum).Maximum
$peakMB = ($samples | Measure-Object workingSetMB -Maximum).Maximum
# Least-squares slope of the working set over the second half, in MB per wall hour.
$tail = @($samples | Where-Object { $_.wallSeconds -ge $windowSeconds / 2 })
$slope = 0.0
if ($tail.Count -ge 3) {
    $mx = ($tail | Measure-Object wallSeconds -Average).Average; $my = ($tail | Measure-Object workingSetMB -Average).Average
    $num = 0.0; $den = 0.0
    foreach ($s in $tail) { $num += ($s.wallSeconds - $mx) * ($s.workingSetMB - $my); $den += ($s.wallSeconds - $mx) * ($s.wallSeconds - $mx) }
    if ($den -gt 0) { $slope = [Math]::Round($num / $den * 3600, 1) }
}
$maxSave = ($samples | Measure-Object saveBytes -Maximum).Maximum
$warmSave = ($warm | Measure-Object saveBytes -Maximum).Maximum
$serverErrors = 0
if ($summary) { foreach ($p in $summary.status.PSObject.Properties) { if ([int]$p.Name -ge 500) { $serverErrors += [int]$p.Value } } }

Check 'no request failed outside a throttle' ($counts.failures -eq 0) "failures=$($counts.failures)"
Check 'the load reached the server' (($counts.moves -gt 100) -and ($counts.polls -gt 100) -and ($counts.actions -gt 20)) `
    "moves=$($counts.moves) polls=$($counts.polls) actions=$($counts.actions)"
Check 'the server served the whole window' ($null -ne $summary -and [double]$summary.uptimeSeconds -ge $windowSeconds) "uptime=$($summary.uptimeSeconds)s"
Check 'no server error was served' ($serverErrors -eq 0) "5xx=$serverErrors"
Check 'at least one rest cycle ran' ($rests.Count -ge 1) "cycles=$($rests.Count)"
Check 'every resting player was pruned' (@($rests | Where-Object { -not $_.pruned }).Count -eq 0) `
    (($rests | ForEach-Object { "$($_.player)@$($_.atSeconds)s census=$($_.prunedCensus)" }) -join '; ')
Check 'every pruned player rejoined a four-player valley' (@($rests | Where-Object { -not $_.rejoined }).Count -eq 0)
Check 'the session census never went above four' (@($samples | Where-Object { $_.players -gt 4 }).Count -eq 0)
Check 'the save stays small' ($maxSave -lt 65536) "max=$maxSave B"
Check 'the save did not grow with uptime' (($last.saveBytes - $warmSave) -lt 4096) "warm=$warmSave last=$($last.saveBytes)"
Check 'one backup generation is kept' ($last.backupBytes -gt 0) "bak=$($last.backupBytes) B"
$memoryBudget = [Math]::Max(64, $baselineMB * 0.5)
Check 'memory settled instead of climbing' (($last.workingSetMB - $baselineMB) -lt $memoryBudget) `
    "start=$($first.workingSetMB) warm=$baselineMB last=$($last.workingSetMB) peak=$peakMB MB slope=$slope MB/h budget=+$memoryBudget MB"
Check 'handles and threads stayed bounded' (($last.handles - ($warm | Measure-Object handles -Maximum).Maximum) -lt 500 -and $last.threads -lt 200) `
    "handles=$($first.handles)->$($last.handles) threads=$($first.threads)->$($last.threads)"

$result = [ordered]@{
    passed = ($failed.Count -eq 0)
    windowSeconds = $windowSeconds
    gameHours = [Math]::Round($windowSeconds / 60.0, 2)
    load = $counts
    memory = [ordered]@{ startMB = $first.workingSetMB; warmMB = $baselineMB; lastMB = $last.workingSetMB; peakMB = $peakMB; slopeMBPerHour = $slope; privateLastMB = $last.privateMB }
    save = [ordered]@{ warmBytes = $warmSave; lastBytes = $last.saveBytes; maxBytes = $maxSave; backupBytes = $last.backupBytes; saves = $last.saves }
    rests = @($rests)
    checks = @($checks)
    diagnostics = $summary
    ranAtUtc = [DateTime]::UtcNow.ToString('o')
}
[IO.File]::WriteAllText((Join-Path $runDir 'summary.json'), ($result | ConvertTo-Json -Depth 8), [Text.Encoding]::UTF8)
# A green run drops its save; a red one keeps it for inspection.
if ($failed.Count -eq 0) { Start-Sleep -Milliseconds 300; Remove-Item -LiteralPath $savePath, ($savePath + '.bak') -Force -ErrorAction SilentlyContinue }
Write-Host ("Artifacts: {0}" -f $runDir)
if ($failed.Count -gt 0) { Write-Host ("FAILED: " + ($failed -join ', ')); exit 1 }
Write-Host 'Soak passed.'
exit 0
