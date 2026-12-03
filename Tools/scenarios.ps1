# Scripted scenario harness: one command, fresh save per scenario, assertions on the server's
# authoritative snapshot, and a pass/fail artifact for each run.
#
# Each scenario owns the server it starts (never a listener it did not create), drives the real
# HTTP API the Unity client uses, and cleans its save and process afterwards. A scenario that
# fails still writes its artifact and the remaining scenarios still run.
#
# Usage:
#   powershell -NoProfile -File Tools/scenarios.ps1
#   powershell -NoProfile -File Tools/scenarios.ps1 -Scenario ping
param(
    [ValidateSet('all', 'farm', 'trade', 'interior', 'combat', 'reconnect', 'ping', 'hunt', 'soak', 'profile')]
    [string]$Scenario = 'all',
    [string]$Url = 'http://127.0.0.1:5299',
    [int]$MaxLogBytes = 4000000,
    # Soak load window in seconds. The default keeps the full gate in the minutes range.
    [int]$SoakSeconds = 40,
    # Adds the ~130 s idle-prune phase (PlayerSession.IdleSeconds is 120). Off by default so the
    # gate stays short; run `-Scenario soak -SoakIdlePrune` for the full proof.
    [switch]$SoakIdlePrune,
    # Load window of the performance profile. Longer windows smooth out the percentile noise but
    # cost the same time in the gate, so the default stays inside the minutes range.
    [int]$ProfileSeconds = 30,
    # Server build to drive. Defaults to the usual Debug output; point it elsewhere when another
    # process (a review player, an open Editor) is holding Server/bin and the build had to land
    # in its own directory.
    [string]$ServerDll = ''
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dll = if ($ServerDll) { $ServerDll } else { Join-Path $root 'Server\bin\Debug\net8.0\StorybookFarm.Server.dll' }
$artifacts = Join-Path $root 'Artifacts\scenarios'
$runId = Get-Date -Format 'yyyyMMdd-HHmmss'
$runDir = Join-Path $artifacts ('run-' + $runId)

if (-not (Test-Path -LiteralPath $dll)) {
    throw "Server build not found at $dll. Run 'dotnet build Server' first."
}
New-Item -ItemType Directory -Force -Path $runDir | Out-Null

$script:server = $null
$script:serverDir = $null
$script:checks = New-Object System.Collections.ArrayList
$script:results = New-Object System.Collections.ArrayList

function Check {
    param([string]$Name, [bool]$Ok, [string]$Detail = '')
    [void]$script:checks.Add([ordered]@{ name = $Name; ok = $Ok; detail = $Detail })
    if (-not $Ok) { throw ("check failed: {0} ({1})" -f $Name, $Detail) }
}

# ---- HTTP ---------------------------------------------------------------------------------

function Invoke-Api {
    param([string]$Method, [string]$Path, [string]$Token = '', $Body = $null)
    $headers = @{}
    if ($Token) { $headers['Authorization'] = 'Bearer ' + $Token }
    $request = @{
        Uri = $Url + $Path
        Method = $Method
        Headers = $headers
        UseBasicParsing = $true
        TimeoutSec = 20
    }
    if ($null -ne $Body) {
        $request['Body'] = ($Body | ConvertTo-Json -Compress -Depth 8)
        $request['ContentType'] = 'application/json'
    }
    try {
        $response = Invoke-WebRequest @request
        $json = $null
        if ($response.Content) {
            try { $json = $response.Content | ConvertFrom-Json } catch { $json = $null }
        }
        return [pscustomobject]@{ Status = [int]$response.StatusCode; Body = $json }
    }
    catch {
        $response = $_.Exception.Response
        if (-not $response) { throw }
        $status = 0
        try { $status = [int]$response.StatusCode } catch { $status = 0 }
        $text = $_.ErrorDetails.Message
        if (-not $text) {
            try {
                $reader = New-Object IO.StreamReader($response.GetResponseStream())
                $text = $reader.ReadToEnd()
            } catch { $text = '' }
        }
        $json = $null
        if ($text) {
            try { $json = $text | ConvertFrom-Json } catch { $json = $null }
        }
        return [pscustomobject]@{ Status = $status; Body = $json }
    }
}

function Wait-Health {
    param([int]$Seconds = 25)
    $deadline = (Get-Date).AddSeconds($Seconds)
    while ((Get-Date) -lt $deadline) {
        try {
            $response = Invoke-WebRequest -Uri ($Url + '/health') -UseBasicParsing -TimeoutSec 2
            if ([int]$response.StatusCode -ge 200 -and [int]$response.StatusCode -lt 300) { return }
        } catch { }
        Start-Sleep -Milliseconds 250
    }
    throw "Server /health did not answer within $Seconds s; see $script:serverDir\server.log"
}

function Start-ScenarioServer {
    param([string]$Name, [string[]]$Extra = @())
    $port = ([Uri]$Url).Port
    if (Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue) {
        throw "Port $port is already in use; refusing to touch a listener this script did not start."
    }
    $dir = Join-Path $runDir $Name
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    $arguments = @($dll, '--urls', $Url,
        ('--Farm:SavePath=' + (Join-Path $dir 'farm.json')), '--Farm:GrowSeconds', '1') + $Extra
    $script:server = Start-Process -FilePath 'dotnet' -ArgumentList $arguments -WorkingDirectory $root `
        -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $dir 'server.log') `
        -RedirectStandardError (Join-Path $dir 'server.err.log')
    $script:serverDir = $dir
    Wait-Health
    return $dir
}

function Stop-ScenarioServer {
    param([bool]$Passed)
    if ($script:server -and -not $script:server.HasExited) {
        Stop-Process -Id $script:server.Id -Force
    }
    $script:server = $null
    Start-Sleep -Milliseconds 300
    # A green run leaves no save behind; a red one keeps its state for inspection.
    if ($Passed -and $script:serverDir -and (Test-Path -LiteralPath $script:serverDir)) {
        foreach ($name in @('farm.json', 'farm.json.lock', 'farm.json.bak', 'farm.json.bak.tmp')) {
            $path = Join-Path $script:serverDir $name
            # A killed server can hold its save lock for a moment after Stop-Process returns, and
            # $ErrorActionPreference is 'Stop' here: an unguarded Remove-Item turned a green
            # profile run into an abort that skipped the result table and the artifact. Cleanup is
            # best effort and must never decide the outcome of the run.
            for ($attempt = 0; $attempt -lt 10; $attempt++) {
                if (-not (Test-Path -LiteralPath $path)) { break }
                try { Remove-Item -LiteralPath $path -Force -ErrorAction Stop; break }
                catch { Start-Sleep -Milliseconds 200 }
            }
        }
    }
}

function Join-Farmer {
    # -Catalog joins the way the Unity client does: take the authored valley once and be sent
    # state alone afterwards. Scenarios that assert on labels and dialogue join without it.
    param([string]$Name, [string]$Claim, [switch]$Catalog)
    $reply = Invoke-Api 'Post' '/api/join' '' ([ordered]@{
        name = $Name; contentHash = ''; claim = $Claim; wantsCatalog = [bool]$Catalog
    })
    if ($reply.Status -ne 200) { throw "join $Name failed with $($reply.Status): $($reply.Body.message)" }
    return $reply.Body.token
}

function Get-Farm {
    param([string]$Token)
    $reply = Invoke-Api 'Get' '/api/farm' $Token
    if ($reply.Status -ne 200) { throw "farm poll failed with $($reply.Status)" }
    return $reply.Body
}

function Invoke-SoakRequest {
    # A 429 is the server asking a client to slow down, not a failure: retry briefly and keep the
    # session. Anything else that is not a 200 is counted by the caller.
    param([string]$Method, [string]$Path, [string]$Token = '', $Body = $null)
    $reply = $null
    for ($attempt = 0; $attempt -lt 3; $attempt++) {
        $reply = Invoke-Api $Method $Path $Token $Body
        if ($reply.Status -ne 429) { return $reply }
        Start-Sleep -Milliseconds 300
    }
    return $reply
}

function Act {
    param([string]$Token, [hashtable]$Fields)
    $body = [ordered]@{ commandId = [Guid]::NewGuid().ToString() }
    foreach ($key in $Fields.Keys) { $body[$key] = $Fields[$key] }
    $reply = Invoke-Api 'Post' '/api/action' $Token $body
    if ($reply.Status -ne 200) { throw "action $($Fields.action) failed with $($reply.Status): $($reply.Body.message)" }
    return $reply.Body
}

function Move-To {
    # Far-region routes can be 200+ m; 40 s only covered the old village-sized test map.
    param([string]$Token, [string]$Name, [double]$X, [double]$Z, [int]$Seconds = 120,
        [string]$KeepAliveToken = '')
    $deadline = (Get-Date).AddSeconds($Seconds)
    $steps = 0
    while ((Get-Date) -lt $deadline) {
        $farm = Get-Farm $Token
        $me = @($farm.players) | Where-Object { $_.name -eq $Name } | Select-Object -First 1
        if (-not $me) { throw "$Name is not in the snapshot." }
        $dx = $X - [double]$me.x
        $dz = $Z - [double]$me.z
        $distance = [Math]::Sqrt($dx * $dx + $dz * $dz)
        if ($distance -lt 0.35) { return }
        $move = Invoke-Api 'Post' '/api/move' $Token ([ordered]@{ x = $dx / $distance; z = $dz / $distance })
        if ($move.Status -ne 200) { throw "move failed with $($move.Status)" }
        $steps++
        if ($KeepAliveToken -and $steps % 20 -eq 0) { Get-Farm $KeepAliveToken | Out-Null }
        Start-Sleep -Milliseconds 110
    }
    throw "$Name did not reach $X,$Z in $Seconds s."
}

function Item-Count {
    param($Farm, [string]$Player, [string]$Item)
    $me = @($Farm.players) | Where-Object { $_.name -eq $Player } | Select-Object -First 1
    if (-not $me) { return -1 }
    $slot = @($me.items) | Where-Object { $_.item -eq $Item }
    if ($slot.Count -eq 0) { return 0 }
    return [int]$slot[0].count
}

function Player-Of {
    param($Farm, [string]$Name)
    return @($Farm.players) | Where-Object { $_.name -eq $Name } | Select-Object -First 1
}

function Enemy-Of {
    param($Farm, [int]$Id)
    return @($Farm.enemies) | Where-Object { $_.id -eq $Id } | Select-Object -First 1
}

function Distance-Between {
    param($A, $B)
    $dx = [double]$A.x - [double]$B.x
    $dz = [double]$A.z - [double]$B.z
    return [Math]::Sqrt($dx * $dx + $dz * $dz)
}

# ---- scenarios ------------------------------------------------------------------------------

function Scenario-Farm {
    Start-ScenarioServer 'farm' | Out-Null
    $token = Join-Farmer 'Farm Ada' 'scenario-farm'
    $start = Get-Farm $token
    Check 'fresh save starts with six seeds' ($start.seeds -eq 6) "seeds=$($start.seeds)"
    Check 'six beds start empty' (@($start.plots | Where-Object { $_.stage -eq 'empty' }).Count -eq 6)

    Move-To $token 'Farm Ada' -3 0
    $plant = Act $token @{ action = 'plant'; plotId = 0 }
    Check 'plant accepted' ($plant.ok -eq $true) $plant.message
    Check 'one seed consumed' ($plant.farm.seeds -eq 5) "seeds=$($plant.farm.seeds)"
    $plot = @($plant.farm.plots) | Where-Object { $_.id -eq 0 }
    Check 'bed is planted' ($plot.stage -eq 'planted') "stage=$($plot.stage)"

    $water = Act $token @{ action = 'water'; plotId = 0 }
    Check 'water accepted' ($water.ok -eq $true) $water.message
    Check 'watering names the seasonal timer' ($water.message -match 'Ready in \d+s') $water.message
    $plot = @($water.farm.plots) | Where-Object { $_.id -eq 0 }
    Check 'bed is watered' ($plot.stage -eq 'watered') "stage=$($plot.stage)"

    # The shipped base timer is scaled by the season; one second plus slack covers winter dormancy.
    Start-Sleep -Milliseconds 2600
    $before = Get-Farm $token
    $yield = [int]$before.world.harvestYield
    $plot = @($before.plots) | Where-Object { $_.id -eq 0 }
    Check 'crop ripened on the seasonal timer' ($plot.stage -eq 'ready') "stage=$($plot.stage)"
    $harvest = Act $token @{ action = 'harvest'; plotId = 0 }
    Check 'harvest accepted' ($harvest.ok -eq $true) $harvest.message
    Check 'harvest pays the season''s yield' (($harvest.farm.harvest - $before.harvest) -eq $yield) `
        "delta=$($harvest.farm.harvest - $before.harvest) yield=$yield season=$($before.world.seasonName)"
    Check 'harvested bed is empty again' ((@($harvest.farm.plots) | Where-Object { $_.id -eq 0 }).stage -eq 'empty')
    $soil = @($harvest.farm.plots) | Where-Object { $_.id -eq 0 }
    $saleExpected = [int]$harvest.farm.harvestValue
    Check 'harvest drains the bed and records produce quality' `
        (($soil.richness -eq 41) -and ($harvest.farm.harvestQuality -eq 55) -and ($harvest.farm.harvestValue -gt (8 * $yield))) `
        "soil=$($soil.richness) quality=$($harvest.farm.harvestQuality) value=$($harvest.farm.harvestValue)"
    $compost = Act $token @{ action = 'tend'; plotId = 0 }
    Check 'compost spends one crate and restores the bed' `
        (($compost.ok -eq $true) -and ($compost.farm.harvest -eq ($harvest.farm.harvest - 1)) -and `
         ((@($compost.farm.plots) | Where-Object { $_.id -eq 0 }).richness -eq 61)) `
        "ok=$($compost.ok) crates=$($compost.farm.harvest) soil=$((@($compost.farm.plots) | Where-Object { $_.id -eq 0 }).richness)"
    if ($compost.farm.harvest -eq 0) {
        Move-To $token 'Farm Ada' -3 0
        $secondPlant = Act $token @{ action = 'plant'; plotId = 0 }
        $secondWater = Act $token @{ action = 'water'; plotId = 0 }
        Start-Sleep -Milliseconds 2600
        $secondHarvest = Act $token @{ action = 'harvest'; plotId = 0 }
        Check 'second crop leaves produce after compost' (($secondPlant.ok -eq $true) -and ($secondWater.ok -eq $true) -and ($secondHarvest.ok -eq $true)) `
            "plant=$($secondPlant.ok) water=$($secondWater.ok) harvest=$($secondHarvest.ok)"
        $saleExpected = [int]$secondHarvest.farm.harvestValue
    }
    Move-To $token 'Farm Ada' 6 -3
    $sale = Act $token @{ action = 'sell' }
    Check 'market sale pays the exact quality adjusted value' `
        (($sale.ok -eq $true) -and ($sale.farm.harvest -eq 0) -and ($sale.farm.coins -eq (30 + $saleExpected))) `
        "ok=$($sale.ok) coins=$($sale.farm.coins)"
}

function Scenario-Trade {
    Start-ScenarioServer 'trade' | Out-Null
    $alice = Join-Farmer 'Trade Alice' 'scenario-trade-a'
    $bob = Join-Farmer 'Trade Bob' 'scenario-trade-b'
    $aliceCrop = Item-Count (Get-Farm $alice) 'Trade Alice' 'crop'
    Check 'the offerer carries the crop' ($aliceCrop -eq 1) "crop=$aliceCrop"

    $offer = Act $alice @{ action = 'tradeOffer'; target = 'Trade Bob'; item = 'crop'; amount = 1 }
    Check 'offer accepted' ($offer.ok -eq $true) $offer.message
    $bobFarm = Get-Farm $bob
    Check 'recipient sees the offer' (@($bobFarm.trades | Where-Object { $_.to -eq 'Trade Bob' }).Count -eq 1)

    $accept = Act $bob @{ action = 'tradeAccept'; target = 'Trade Alice' }
    Check 'accept accepted' ($accept.ok -eq $true) $accept.message
    Check 'sender gave the crop' ((Item-Count $accept.farm 'Trade Alice' 'crop') -eq 0) `
        "crop=$(Item-Count $accept.farm 'Trade Alice' 'crop')"
    Check 'recipient received the crop' ((Item-Count $accept.farm 'Trade Bob' 'crop') -eq 2) `
        "crop=$(Item-Count $accept.farm 'Trade Bob' 'crop')"
    Check 'the book has no open offers left' (@($accept.farm.trades).Count -eq 0)
}

function Scenario-Interior {
    Start-ScenarioServer 'interior' | Out-Null
    $token = Join-Farmer 'Interior Ada' 'scenario-interior'
    Move-To $token 'Interior Ada' -7 3.5

    $enter = Act $token @{ action = 'enter'; interiorId = 'cottage' }
    Check 'enter accepted' ($enter.ok -eq $true) $enter.message
    $me = Player-Of $enter.farm 'Interior Ada'
    Check 'the server moved the session into the room' ($me.interiorId -eq 'cottage') "room=$($me.interiorId)"
    Check 'the room exposes its own chest' (@($enter.farm.containers | Where-Object { $_.id -eq 'chest:cottage' }).Count -eq 1)
    Check 'another room''s chest stays private' (@($enter.farm.containers | Where-Object { $_.id -eq 'chest:smithy' }).Count -eq 0)

    $exit = Act $token @{ action = 'exitInterior' }
    Check 'exit accepted' ($exit.ok -eq $true) $exit.message
    $me = Player-Of $exit.farm 'Interior Ada'
    Check 'the session is outdoors again' ($me.interiorId -eq '') "room=$($me.interiorId)"
    Check 'the exit lands beside the door' (([Math]::Abs([double]$me.z - 4.8) -lt 0.6)) "z=$($me.z)"
}

function Scenario-Combat {
    Start-ScenarioServer 'combat' | Out-Null
    $token = Join-Farmer 'Combat Ada' 'scenario-combat'
    $far = Act $token @{ action = 'attack'; enemyId = 0 }
    Check 'attacking from the spawn is refused' ($far.ok -eq $false) $far.message
    Check 'the refusal explains the distance' ($far.message -match 'Move closer') $far.message

    $wolf = Enemy-Of (Get-Farm $token) 0
    Move-To $token 'Combat Ada' $wolf.x $wolf.z 120
    $before = Get-Farm $token
    $wolf = @($before.enemies) | Where-Object { $_.id -eq 0 }
    Check 'the wolf is alive before the blow' ($wolf.alive -eq $true) "health=$($wolf.health)"
    $hit = Act $token @{ action = 'attack'; enemyId = 0 }
    Check 'attack accepted in range' ($hit.ok -eq $true) $hit.message
    $wolfAfter = @($hit.farm.enemies) | Where-Object { $_.id -eq 0 }
    Check 'the enemy lost health on the server' ([int]$wolfAfter.health -lt [int]$wolf.health) `
        "before=$($wolf.health) after=$($wolfAfter.health)"
    $me = Player-Of $hit.farm 'Combat Ada'
    Check 'the enemy struck back' ([int]$me.health -lt 100) "health=$($me.health)"
}

function Scenario-Reconnect {
    Start-ScenarioServer 'reconnect' | Out-Null
    $first = Join-Farmer 'Reconnect Ada' 'scenario-claim'
    $coins = [int](Get-Farm $first).coins
    Act $first @{ action = 'ping' } | Out-Null
    $wrong = Invoke-Api 'Post' '/api/join' '' ([ordered]@{ name = 'Reconnect Ada'; contentHash = ''; claim = 'not-the-claim' })
    Check 'a wrong secret is refused with 409' ($wrong.Status -eq 409) "status=$($wrong.Status)"

    $leave = Invoke-Api 'Post' '/api/leave' $first
    Check 'leave accepted' ($leave.Status -eq 200) "status=$($leave.Status)"
    $second = Join-Farmer 'Reconnect Ada' 'scenario-claim'
    $rejoined = Get-Farm $second
    Check 'the same claim restores the same purse' ([int]$rejoined.coins -eq $coins) `
        "coins=$($rejoined.coins) expected=$coins"
    Check 'a reconnect gets its own session' ($second -ne $first)
}

function Scenario-Ping {
    # Two independent client connections (two tokens, two sessions) against one server. Every
    # assertion below reads the snapshot that client actually receives, never server internals.
    Start-ScenarioServer 'ping' | Out-Null
    $alice = Join-Farmer 'Ping Alice' 'scenario-ping-a'
    $bob = Join-Farmer 'Ping Bob' 'scenario-ping-b'
    Check 'the two clients hold different sessions' ($alice -ne $bob)
    # Walk the pinger away first: if both stood at the spawn, a marker placed at the observer's
    # own position would pass the next check by accident.
    Move-To $alice 'Ping Alice' 6 -3
    $walked = Get-Farm $alice
    $pinger = Player-Of $walked 'Ping Alice'
    $observer = Player-Of $walked 'Ping Bob'
    $apart = [Math]::Sqrt([Math]::Pow([double]$pinger.x - [double]$observer.x, 2) +
                         [Math]::Pow([double]$pinger.z - [double]$observer.z, 2))
    Check 'the pinger stands away from the observer' ($apart -gt 5) "distance=$([Math]::Round($apart, 1))"

    $ping = Act $alice @{ action = 'ping' }
    Check 'ping accepted for the first client' ($ping.ok -eq $true) $ping.message
    $aliceView = Player-Of $ping.farm 'Ping Alice'

    $bobView = Get-Farm $bob
    $seen = Player-Of $bobView 'Ping Alice'
    Check 'the second client receives the waypoint' ([long]$seen.pingAtUnixMs -gt 0) `
        "pingAt=$($seen.pingAtUnixMs)"
    $observedBob = Player-Of $bobView 'Ping Bob'
    Check 'the waypoint sits at the pinger''s authoritative position' `
        (([Math]::Abs([double]$seen.pingX - [double]$aliceView.x) -lt 0.01) -and
         ([Math]::Abs([double]$seen.pingZ - [double]$aliceView.z) -lt 0.01)) `
        "ping=$($seen.pingX),$($seen.pingZ) pinger=$($aliceView.x),$($aliceView.z)"
    $offObserver = [Math]::Sqrt([Math]::Pow([double]$seen.pingX - [double]$observedBob.x, 2) +
                                [Math]::Pow([double]$seen.pingZ - [double]$observedBob.z, 2))
    Check 'the waypoint is not the observer''s own position' ($offObserver -gt 5) `
        "distance=$([Math]::Round($offObserver, 1))"
    Check 'the other player''s own session has no marker' `
        ([long](Player-Of $bobView 'Ping Bob').pingAtUnixMs -eq 0)

    # A client cannot choose where its ping lands: the envelope has no coordinate fields at all.
    $forged = Invoke-Api 'Post' '/api/action' $alice ([ordered]@{
        commandId = [Guid]::NewGuid().ToString(); action = 'ping'; pingX = 42; pingZ = 42 })
    Check 'a client-supplied ping position is rejected' ($forged.Status -eq 400) "status=$($forged.Status)"
    Check 'the rejection names the forbidden field' ($forged.Body.message -match 'pingX') $forged.Body.message

    # Still inside the 3 s window a second snapshot must keep the same waypoint.
    Start-Sleep -Milliseconds 900
    $later = Player-Of (Get-Farm $bob) 'Ping Alice'
    Check 'the waypoint survives inside its lifetime' `
        ([long]$later.pingAtUnixMs -eq [long]$seen.pingAtUnixMs) `
        "first=$($seen.pingAtUnixMs) later=$($later.pingAtUnixMs)"

    $quick = Act $alice @{ action = 'ping' }
    Check 'a second ping inside the cooldown is rejected' ($quick.ok -eq $false) $quick.message
    Check 'the cooldown refusal names the wait' ($quick.message -match 'cooling down') $quick.message

    Start-Sleep -Milliseconds 2200
    $again = Act $alice @{ action = 'ping' }
    Check 'ping accepted after the cooldown' ($again.ok -eq $true) $again.message

    Start-Sleep -Milliseconds 3200
    $expired = Player-Of (Get-Farm $bob) 'Ping Alice'
    Check 'the waypoint is absent after its lifetime' ([long]$expired.pingAtUnixMs -eq 0) `
        "pingAt=$($expired.pingAtUnixMs)"
    Check 'its position is cleared with it' `
        (([double]$expired.pingX -eq 0) -and ([double]$expired.pingZ -eq 0)) `
        "ping=$($expired.pingX),$($expired.pingZ)"

    # A room has its own coordinate space, so the server refuses instead of advertising a marker
    # every other client would draw in the wrong place.
    Move-To $alice 'Ping Alice' -7 3.5
    $enter = Act $alice @{ action = 'enter'; interiorId = 'cottage' }
    Check 'the pinger steps inside the cottage' ($enter.ok -eq $true) $enter.message
    $indoor = Act $alice @{ action = 'ping' }
    Check 'a ping inside an interior is refused' ($indoor.ok -eq $false) $indoor.message
    Check 'the refusal says to step outside' ($indoor.message -match 'outside') $indoor.message
    $indoorView = Player-Of (Get-Farm $bob) 'Ping Alice'
    Check 'an indoor attempt advertises no waypoint' ([long]$indoorView.pingAtUnixMs -eq 0) `
        "pingAt=$($indoorView.pingAtUnixMs)"
    $exit = Act $alice @{ action = 'exitInterior' }
    Check 'the pinger steps back outside' ($exit.ok -eq $true) $exit.message
}

function Scenario-Hunt {
    # Two independent clients: one baits the pack, the other only watches the wire. Every
    # assertion below reads the watcher's snapshot, so the proof is the protocol rather than the
    # server's own bookkeeping. Resolve the authored post from the same world snapshot clients use.
    # The hunt's choreography (chase, lose sight inside the leash, search the trail) depends on the
    # wolf and the scripted player advancing together. With the 20 Hz world tick the wolf runs in
    # real time while this script's player only moves when a request lands, so on a loaded machine
    # the trail ends up past the 22 m leash and the search never happens. Run the hunt poll-driven
    # (Farm:TickHz=0); the ticking world's chase and bites are covered by Tests/WorldTickTests.cs
    # and Tests/EnemyCourageTests.cs, and soak/profile run with the tick on.
    Start-ScenarioServer 'hunt' @('--Farm:TickHz', '0') | Out-Null
    $hunter = Join-Farmer 'Hunt Ada' 'scenario-hunt'
    $watcher = Join-Farmer 'Hunt Watch' 'scenario-hunt-watch'
    Check 'the two clients hold different sessions' ($hunter -ne $watcher)

    $farm = Get-Farm $watcher
    $wolfHome = Enemy-Of $farm 0
    $homeX = [double]$wolfHome.x
    $homeZ = [double]$wolfHome.z
    $facingLength = [Math]::Sqrt($homeX * $homeX + $homeZ * $homeZ)
    $forwardX = -$homeX / $facingLength
    $forwardZ = -$homeZ / $facingLength
    $sideX = -$forwardZ
    $sideZ = $forwardX

    # Take the same wide route used by the deterministic AI tests, then close from behind.
    Move-To $hunter 'Hunt Ada' ($homeX + 120) ($homeZ - 100) 120 $watcher
    Move-To $hunter 'Hunt Ada' ($homeX - 30) ($homeZ - 40) 120 $watcher
    Move-To $hunter 'Hunt Ada' ($homeX - $forwardX * 20 - $sideX * 8) `
        ($homeZ - $forwardZ * 20 - $sideZ * 8) 120 $watcher
    Move-To $hunter 'Hunt Ada' ($homeX - $forwardX * 6 - $sideX * 8) `
        ($homeZ - $forwardZ * 6 - $sideZ * 8) 120 $watcher
    $me = Player-Of $farm 'Hunt Ada'
    $farm = Get-Farm $watcher
    $me = Player-Of $farm 'Hunt Ada'
    $wolf = Enemy-Of $farm 0
    $behind = Distance-Between $wolf $me
    Check 'the approach stayed inside the wolf''s sight radius' ($behind -lt 12) `
        "gap=$([Math]::Round($behind, 2))"
    Check 'approaching from behind leaves the wolf grazing' ($wolf.state -eq 'idle') `
        "state=$($wolf.state) target=$($wolf.target)"
    Check 'a grazing wolf has not moved from its post' `
        (([Math]::Abs([double]$wolf.x - $homeX) -lt 0.01) -and ([Math]::Abs([double]$wolf.z - $homeZ) -lt 0.01)) `
        "at=$($wolf.x),$($wolf.z)"
    Check 'and it is hunting nobody' ([string]::IsNullOrEmpty($wolf.target)) "target=$($wolf.target)"

    # Walk the last leg by hand so the exact tick the pack wakes up is observable.
    $alertGap = -1.0
    $alertMate = ''
    $deadline = (Get-Date).AddSeconds(20)
    while ((Get-Date) -lt $deadline) {
        $farm = Get-Farm $watcher
        $wolf = Enemy-Of $farm 0
        if ($wolf.state -eq 'chasing') {
            $alertGap = Distance-Between (Enemy-Of $farm 1) (Player-Of $farm 'Hunt Ada')
            $alertMate = (Enemy-Of $farm 1).state
            break
        }
        $me = Player-Of $farm 'Hunt Ada'
        $dx = ($homeX + $forwardX * 7) - [double]$me.x
        $dz = ($homeZ + $forwardZ * 7) - [double]$me.z
        $distance = [Math]::Sqrt($dx * $dx + $dz * $dz)
        if ($distance -lt 0.3) { break }
        Invoke-Api 'Post' '/api/move' $hunter ([ordered]@{ x = $dx / $distance; z = $dz / $distance }) | Out-Null
        Start-Sleep -Milliseconds 60
    }
    $farm = Get-Farm $watcher
    $wolf = Enemy-Of $farm 0
    $me = Player-Of $farm 'Hunt Ada'
    Check 'the wolf notices a player in its sight cone' ($wolf.state -eq 'chasing') "state=$($wolf.state)"
    Check 'the hunt names its prey' ($wolf.target -eq 'Hunt Ada') "target=$($wolf.target)"
    Check 'a pack mate answers the howl' ($alertMate -eq 'chasing') "mate=$($alertMate)"
    Check 'the mate never had the player in its own sight' ($alertGap -gt 12) `
        "gap=$([Math]::Round($alertGap, 2))"
    Check 'the whole pack hunts the same player' ((Enemy-Of $farm 1).target -eq 'Hunt Ada') `
        "target=$((Enemy-Of $farm 1).target)"

    $before = Distance-Between $wolf $me
    Start-Sleep -Milliseconds 1200
    $farm = Get-Farm $watcher
    $chasingWolf = Enemy-Of $farm 0
    $after = Distance-Between $chasingWolf (Player-Of $farm 'Hunt Ada')
    Check 'the chase closes the distance' ($after -lt $before) `
        "$([Math]::Round($before, 2))m -> $([Math]::Round($after, 2))m"
    $offPost = Distance-Between $chasingWolf ([pscustomobject]@{ x = $homeX; z = $homeZ })
    Check 'it leaves its post to give chase' ($offPost -gt 0.5) "moved=$([Math]::Round($offPost, 2))m"

    # Run for the border. Perception is 12 m; a beast with no memory would snap back to its post
    # on the very tick the gap opens, so the state sampled at that tick is the whole point.
    $lossState = ''
    $lossTarget = ''
    $lossGap = 0.0
    $lossLeash = 0.0
    $deadline = (Get-Date).AddSeconds(30)
    while ((Get-Date) -lt $deadline) {
        $farm = Get-Farm $watcher
        $wolf = Enemy-Of $farm 0
        $me = Player-Of $farm 'Hunt Ada'
        $gap = Distance-Between $wolf $me
        if ($gap -gt 12.5) {
            $lossState = $wolf.state
            $lossTarget = $wolf.target
            $lossGap = $gap
            # How much leash was left at the moment sight broke. A chase that strays 22 m from
            # the post is called off by the tether, which looks exactly like forgetting the prey,
            # so the number that tells the two apart belongs in the artifact.
            $lossLeash = Distance-Between $wolf ([pscustomobject]@{ x = $homeX; z = $homeZ })
            break
        }
        # Run north, perpendicular to the line back to the beast's post: the gap still opens, but
        # the chase stays inside its 22 m leash so the hunt can end by searching the trail instead
        # of being cut short by the tether and walking home.
        Invoke-Api 'Post' '/api/move' $hunter ([ordered]@{ x = $sideX; z = $sideZ }) | Out-Null
        Start-Sleep -Milliseconds 60
    }
    Check 'the fleeing player breaks the wolf''s line of sight' ($lossGap -gt 12.5) `
        "gap=$([Math]::Round($lossGap, 2))"
    Check 'the wolf keeps hunting what it no longer sees' ($lossState -eq 'chasing') `
        "state=$($lossState) leash=$([Math]::Round($lossLeash, 2))m of 22m"
    Check 'it still remembers who it is after' ($lossTarget -eq 'Hunt Ada') "target=$($lossTarget)"

    # Leave the area entirely, otherwise a beast walking home would re-engage the player who is
    # still standing in the open — correct behaviour, but not what this check is measuring.
    # Walk out while sampling every tick: the search is a transient phase, so a single check after
    # the fact would miss it. The hunter still leaves the area first, exactly as before, otherwise
    # the returning beast would legitimately re-engage the player standing in the open.
    $searchSamples = 0
    $searchFromX = 0.0
    $searchFromZ = 0.0
    $searchToX = 0.0
    $searchToZ = 0.0
    $farAway = $false
    $deadline = (Get-Date).AddSeconds(45)
    while ((Get-Date) -lt $deadline) {
        $farm = Get-Farm $watcher
        $wolf = Enemy-Of $farm 0
        if ($wolf.state -eq 'searching') {
            if ($searchSamples -eq 0) {
                $searchFromX = [double]$wolf.x
                $searchFromZ = [double]$wolf.z
            }
            $searchToX = [double]$wolf.x
            $searchToZ = [double]$wolf.z
            $searchSamples++
        }
        $me = Player-Of $farm 'Hunt Ada'
        $dx = ($homeX - $forwardX * 100) - [double]$me.x
        $dz = ($homeZ - $forwardZ * 100) - [double]$me.z
        $distance = [Math]::Sqrt($dx * $dx + $dz * $dz)
        if ($distance -lt 0.3) { $farAway = $true }
        else {
            Invoke-Api 'Post' '/api/move' $hunter ([ordered]@{ x = $dx / $distance; z = $dz / $distance }) | Out-Null
        }
        if ($farAway -and $wolf.state -ne 'searching' -and $wolf.state -ne 'chasing') { break }
        Start-Sleep -Milliseconds 60
    }
    $searchMove = [Math]::Sqrt([Math]::Pow($searchToX - $searchFromX, 2) + [Math]::Pow($searchToZ - $searchFromZ, 2))
    Check 'the wolf searches the ground where the trail went cold' ($searchSamples -gt 0) `
        "samples=$searchSamples state=$($wolf.state)"
    Check 'the search is a sweep, not a freeze' ($searchMove -gt 0.25) `
        "moved=$([Math]::Round($searchMove, 2))m over $searchSamples samples"
    Check 'the search never wanders far from the trail' ($searchMove -le 7.4) `
        "from=($($searchFromX),$($searchFromZ)) to=($($searchToX),$($searchToZ))"

    # Its memory is bounded: once the window closes the hunt ends and the beast walks home.
    $gaveUp = ''
    $deadline = (Get-Date).AddSeconds(20)
    while ((Get-Date) -lt $deadline) {
        $wolf = Enemy-Of (Get-Farm $watcher) 0
        if ($wolf.state -ne 'chasing' -and $wolf.state -ne 'searching') { $gaveUp = $wolf.state; break }
        Start-Sleep -Milliseconds 250
    }
    Check 'the hunt ends when its memory runs out' ($gaveUp -eq 'returning' -or $gaveUp -eq 'idle') `
        "state=$($gaveUp)"

    $rested = $false
    $deadline = (Get-Date).AddSeconds(25)
    while ((Get-Date) -lt $deadline) {
        $wolf = Enemy-Of (Get-Farm $watcher) 0
        if ($wolf.state -eq 'idle') { $rested = $true; break }
        Start-Sleep -Milliseconds 250
    }
    Check 'the wolf walks back to its post' ($rested)
    $wolf = Enemy-Of (Get-Farm $watcher) 0
    Check 'it grazes at its authored post again' `
        (([Math]::Abs([double]$wolf.x - $homeX) -lt 0.5) -and ([Math]::Abs([double]$wolf.z - $homeZ) -lt 0.5)) `
        "at=$($wolf.x),$($wolf.z)"
    Check 'and has forgotten the prey' ([string]::IsNullOrEmpty($wolf.target)) "target=$($wolf.target)"
}

function Scenario-Soak {
    # Sustained four-player load against one server: every player keeps moving and polling, the
    # world keeps committing, and the run is judged on what the server reports about itself. No
    # wall-clock expectations about gameplay, only stability budgets.
    Start-ScenarioServer 'soak' | Out-Null
    $names = @('Soak Ada', 'Soak Bram', 'Soak Cass', 'Soak Dora')
    $tokens = New-Object System.Collections.ArrayList
    for ($i = 0; $i -lt $names.Count; $i++) {
        [void]$tokens.Add((Join-Farmer $names[$i] ('scenario-soak-' + $i)))
    }
    Check 'all four players hold a session' (@($tokens | Select-Object -Unique).Count -eq 4)
    $opening = Get-Farm $tokens[0]
    Check 'the valley is full with four players' (@($opening.players).Count -eq 4) `
        "players=$(@($opening.players).Count)"
    $savePath = Join-Path $script:serverDir 'farm.json'
    $openSaveBytes = 0
    if (Test-Path -LiteralPath $savePath) { $openSaveBytes = (Get-Item -LiteralPath $savePath).Length }

    $deadline = (Get-Date).AddSeconds($SoakSeconds)
    $tick = 0
    $moves = 0
    $polls = 0
    $actions = 0
    $failures = 0
    $lastFarm = $opening
    while ((Get-Date) -lt $deadline) {
        $tick++
        $sx = if ($tick % 2 -eq 0) { 1.0 } else { -1.0 }
        $sz = if ($tick % 4 -lt 2) { 1.0 } else { -1.0 }
        for ($i = 0; $i -lt 4; $i++) {
            $move = Invoke-SoakRequest 'Post' '/api/move' $tokens[$i] ([ordered]@{ x = 0.7 * $sx; z = 0.7 * $sz })
            if ($move.Status -eq 200) { $moves++ } else { $failures++ }
            $poll = Invoke-SoakRequest 'Get' '/api/farm' $tokens[$i]
            if ($poll.Status -eq 200) { $polls++; $lastFarm = $poll.Body } else { $failures++ }
        }
        # A committed command every third tick, so the save path is under the same load as polls.
        if ($tick % 3 -eq 0) {
            $command = [ordered]@{ commandId = [Guid]::NewGuid().ToString(); action = 'ping' }
            $act = Invoke-SoakRequest 'Post' '/api/action' $tokens[$tick % 4] $command
            if ($act.Status -eq 200) { $actions++ } else { $failures++ }
        }
        Start-Sleep -Milliseconds 90
    }

    Check 'no request failed outside a throttle' ($failures -eq 0) `
        "failures=$failures moves=$moves polls=$polls actions=$actions"
    Check 'the load actually reached the server' (($moves -gt 40) -and ($polls -gt 40) -and ($actions -gt 5)) `
        "moves=$moves polls=$polls actions=$actions ticks=$tick"
    Check 'four players stayed in the snapshot' (@($lastFarm.players).Count -eq 4) `
        "players=$(@($lastFarm.players).Count)"
    Check 'every player is still its own session' `
        (@($lastFarm.players | Where-Object { $names -contains $_.name }).Count -eq 4)

    $closeSaveBytes = 0
    if (Test-Path -LiteralPath $savePath) { $closeSaveBytes = (Get-Item -LiteralPath $savePath).Length }
    Check 'the save stays small after sustained play' ($closeSaveBytes -lt 65536) "bytes=$closeSaveBytes"
    Check 'the save did not grow with uptime' (($closeSaveBytes - $openSaveBytes) -lt 4096) `
        "open=$openSaveBytes close=$closeSaveBytes"
    Check 'one previous generation is kept as a backup' (Test-Path -LiteralPath ($savePath + '.bak'))

    $diag = (Invoke-SoakRequest 'Get' '/diagnostics').Body
    $serverErrors = 0
    foreach ($property in $diag.status.PSObject.Properties) {
        if ([int]$property.Name -ge 500) { $serverErrors += [int]$property.Value }
    }
    Check 'no server error was served during the soak' ($serverErrors -eq 0) "5xx=$serverErrors"
    Check 'the save path was exercised' ([int]$diag.save.total -gt 10) "saves=$($diag.save.total)"
    Check 'snapshots stayed inside the wire budget' ([int]$diag.snapshot.maxBytes -lt 200000) `
        "max=$($diag.snapshot.maxBytes)B"
    Check 'snapshot latency was measured, not assumed' ([int]$diag.snapshot.samples -gt 20) `
        "samples=$($diag.snapshot.samples) p95=$($diag.snapshot.p95Ms)ms"
    Check 'the server kept serving for the whole window' ([double]$diag.uptimeSeconds -ge $SoakSeconds) `
        "uptime=$($diag.uptimeSeconds)s"

    if ($SoakIdlePrune) {
        # Dora stops polling entirely; the other three keep the world hot for longer than the
        # 120 s idle window, so the prune runs on somebody else's request, not on a timer.
        $pruneDeadline = (Get-Date).AddSeconds(128)
        while ((Get-Date) -lt $pruneDeadline) {
            for ($i = 0; $i -lt 3; $i++) { [void](Invoke-SoakRequest 'Get' '/api/farm' $tokens[$i]) }
            Start-Sleep -Milliseconds 500
        }
        $census = @((Invoke-SoakRequest 'Get' '/api/farm' $tokens[0]).Body.players)
        Check 'an idle session is pruned from the valley' ($census.Count -eq 3) "players=$($census.Count)"
        Check 'the pruned player is gone by name' `
            (@($census | Where-Object { $_.name -eq $names[3] }).Count -eq 0)
        $replacement = Join-Farmer 'Soak New' 'scenario-soak-new'
        $refilled = Get-Farm $replacement
        Check 'the freed slot accepts a new player' (@($refilled.players).Count -eq 4) `
            "players=$(@($refilled.players).Count)"
        Check 'the survivors kept their sessions across the prune' `
            (@($refilled.players | Where-Object { $_.name -eq $names[0] }).Count -eq 1)
    }
}

function Scenario-Profile {
    # Performance profile: the same four-player load the soak applies, sampled through
    # /diagnostics while it runs, so the server's own percentiles become a recorded baseline
    # instead of an anecdote. /diagnostics does not measure itself, so sampling does not flatter
    # the numbers it reads. The budgets are deliberately loose (a CI box can be ten times slower
    # than the dev machine); they exist to catch a rebuild-the-world regression, not to benchmark.
    Start-ScenarioServer 'profile' | Out-Null
    $names = @('Prof Ada', 'Prof Bram', 'Prof Cass', 'Prof Dora')
    $tokens = New-Object System.Collections.ArrayList
    for ($i = 0; $i -lt $names.Count; $i++) {
        # The profile measures what the Unity client actually pays, so it joins the same way:
        # with the catalogue taken once at join.
        [void]$tokens.Add((Join-Farmer $names[$i] ('scenario-profile-' + $i) -Catalog))
    }
    [void](Get-Farm $tokens[0])

    $samples = New-Object System.Collections.ArrayList
    $deadline = (Get-Date).AddSeconds($ProfileSeconds)
    $nextSample = (Get-Date)
    $tick = 0
    $moves = 0
    $polls = 0
    $actions = 0
    $failures = 0
    $lastDiag = $null
    while ((Get-Date) -lt $deadline) {
        $tick++
        $sx = if ($tick % 2 -eq 0) { 1.0 } else { -1.0 }
        $sz = if ($tick % 4 -lt 2) { 1.0 } else { -1.0 }
        for ($i = 0; $i -lt 4; $i++) {
            $move = Invoke-SoakRequest 'Post' '/api/move' $tokens[$i] ([ordered]@{ x = 0.7 * $sx; z = 0.7 * $sz })
            if ($move.Status -eq 200) { $moves++ } else { $failures++ }
            $poll = Invoke-SoakRequest 'Get' '/api/farm' $tokens[$i]
            if ($poll.Status -eq 200) { $polls++ } else { $failures++ }
        }
        if ($tick % 3 -eq 0) {
            $command = [ordered]@{ commandId = [Guid]::NewGuid().ToString(); action = 'ping' }
            $act = Invoke-SoakRequest 'Post' '/api/action' $tokens[$tick % 4] $command
            if ($act.Status -eq 200) { $actions++ } else { $failures++ }
        }
        if ((Get-Date) -ge $nextSample) {
            $diag = (Invoke-SoakRequest 'Get' '/diagnostics').Body
            if ($diag) {
                $lastDiag = $diag
                [void]$samples.Add([ordered]@{
                    atSeconds = [double]$diag.uptimeSeconds
                    requestsPerSecond = [double]$diag.requestsPerSecond
                    requestP50Ms = [double]$diag.latency.p50Ms
                    requestP95Ms = [double]$diag.latency.p95Ms
                    requestP99Ms = [double]$diag.latency.p99Ms
                    snapshotP50Ms = [double]$diag.snapshot.p50Ms
                    snapshotP95Ms = [double]$diag.snapshot.p95Ms
                    snapshotP99Ms = [double]$diag.snapshot.p99Ms
                    snapshotMaxBytes = [int]$diag.snapshot.maxBytes
                    saveP50Ms = [double]$diag.save.p50Ms
                    saveP95Ms = [double]$diag.save.p95Ms
                    saveP99Ms = [double]$diag.save.p99Ms
                })
            }
            $nextSample = (Get-Date).AddSeconds(2)
        }
        Start-Sleep -Milliseconds 90
    }
    if (-not $lastDiag) { $lastDiag = (Invoke-SoakRequest 'Get' '/diagnostics').Body }

    Check 'the profile load actually reached the server' `
        (($moves -gt 40) -and ($polls -gt 40) -and ($actions -gt 5)) `
        "moves=$moves polls=$polls actions=$actions ticks=$tick"
    Check 'no request failed outside a throttle' ($failures -eq 0) "failures=$failures"
    Check 'the profile sampled its own run, not one lucky moment' ($samples.Count -ge 5) `
        "samples=$($samples.Count) window=$ProfileSeconds`s"

    # The first sample is warm-up (JIT, first world/content build) and is deliberately excluded
    # from the tail budgets: they are about a sustained bad window, not one cold request.
    $worstRequestP99 = 0.0
    $worstSnapshotP99 = 0.0
    $worstSaveP99 = 0.0
    for ($s = 1; $s -lt $samples.Count; $s++) {
        $sample = $samples[$s]
        if ($sample.requestP99Ms -gt $worstRequestP99) { $worstRequestP99 = $sample.requestP99Ms }
        if ($sample.snapshotP99Ms -gt $worstSnapshotP99) { $worstSnapshotP99 = $sample.snapshotP99Ms }
        if ($sample.saveP99Ms -gt $worstSaveP99) { $worstSaveP99 = $sample.saveP99Ms }
    }

    $serverErrors = 0
    foreach ($property in $lastDiag.status.PSObject.Properties) {
        if ([int]$property.Name -ge 500) { $serverErrors += [int]$property.Value }
    }
    Check 'no server error was served while profiling' ($serverErrors -eq 0) "5xx=$serverErrors"
    # Budgets: 25x the measured dev-box p95 for request latency, 8 ms for a snapshot that is built
    # in well under a millisecond, 80 ms for a save that normally takes single-digit milliseconds.
    Check 'request latency stayed inside the profile budget' ([double]$lastDiag.latency.p95Ms -lt 25) `
        "p50=$($lastDiag.latency.p50Ms)ms p95=$($lastDiag.latency.p95Ms)ms p99=$($lastDiag.latency.p99Ms)ms worstP99=$worstRequestP99`ms"
    Check 'the request tail stayed bounded across the window' ($worstRequestP99 -lt 75) `
        "worstP99=$worstRequestP99`ms"
    Check 'snapshot build stayed inside the poll budget' ([double]$lastDiag.snapshot.p95Ms -lt 8) `
        "p50=$($lastDiag.snapshot.p50Ms)ms p95=$($lastDiag.snapshot.p95Ms)ms p99=$($lastDiag.snapshot.p99Ms)ms worstP99=$worstSnapshotP99`ms"
    Check 'snapshots stayed inside the wire budget' ([int]$lastDiag.snapshot.maxBytes -lt 200000) `
        "max=$($lastDiag.snapshot.maxBytes)B"
    Check 'the save tail stayed inside the persist budget' ([double]$lastDiag.save.p95Ms -lt 80) `
        "p50=$($lastDiag.save.p50Ms)ms p95=$($lastDiag.save.p95Ms)ms p99=$($lastDiag.save.p99Ms)ms worstP99=$worstSaveP99`ms"
    Check 'the save path was exercised often enough to measure' ([int]$lastDiag.save.samples -ge 5) `
        "samples=$($lastDiag.save.samples)"

    $profile = [ordered]@{
        windowSeconds = $ProfileSeconds
        players = 4
        ticks = $tick
        moves = $moves
        polls = $polls
        actions = $actions
        budgets = [ordered]@{
            requestP95Ms = 25
            requestWorstP99Ms = 75
            snapshotP95Ms = 8
            snapshotMaxBytes = 200000
            saveP95Ms = 80
        }
        summary = $lastDiag
        samples = @($samples)
        ranAtUtc = [DateTime]::UtcNow.ToString('o')
    }
    $profilePath = Join-Path $script:serverDir 'profile.json'
    [IO.File]::WriteAllText($profilePath, ($profile | ConvertTo-Json -Depth 8), [Text.Encoding]::UTF8)
    $script:profilePath = $profilePath
    Write-Host ('[profile] p50=' + $lastDiag.latency.p50Ms + 'ms p95=' + $lastDiag.latency.p95Ms +
        'ms p99=' + $lastDiag.latency.p99Ms + 'ms snapshotP95=' + $lastDiag.snapshot.p95Ms +
        'ms saveP95=' + $lastDiag.save.p95Ms + 'ms rps=' + $lastDiag.requestsPerSecond +
        ' samples=' + $samples.Count + ' -> ' + $profilePath)
}

# ---- runner ---------------------------------------------------------------------------------

$all = @(
    @{ name = 'farm'; run = { Scenario-Farm } },
    @{ name = 'trade'; run = { Scenario-Trade } },
    @{ name = 'interior'; run = { Scenario-Interior } },
    @{ name = 'combat'; run = { Scenario-Combat } },
    @{ name = 'reconnect'; run = { Scenario-Reconnect } },
    @{ name = 'ping'; run = { Scenario-Ping } },
    @{ name = 'hunt'; run = { Scenario-Hunt } },
    @{ name = 'soak'; run = { Scenario-Soak } },
    @{ name = 'profile'; run = { Scenario-Profile } }
)
$selected = if ($Scenario -eq 'all') { $all } else { @($all | Where-Object { $_.name -eq $Scenario }) }
if ($selected.Count -eq 0) { throw "Unknown scenario: $Scenario" }

foreach ($entry in $selected) {
    $script:checks = New-Object System.Collections.ArrayList
    $passed = $false
    $errorText = ''
    $logBytes = 0
    try {
        & $entry.run
        $passed = $true
    }
    catch {
        $errorText = $_.Exception.Message
    }
    finally {
        Stop-ScenarioServer -Passed $passed
        if ($script:serverDir) {
            $log = Join-Path $script:serverDir 'server.log'
            if (Test-Path -LiteralPath $log) { $logBytes = (Get-Item -LiteralPath $log).Length }
        }
    }
    $artifact = [ordered]@{
        scenario = $entry.name
        passed = $passed
        error = $errorText
        url = $Url
        serverLogBytes = $logBytes
        checks = @($script:checks)
        ranAtUtc = [DateTime]::UtcNow.ToString('o')
    }
    $file = Join-Path $runDir ($entry.name + '.json')
    [IO.File]::WriteAllText($file, ($artifact | ConvertTo-Json -Depth 8), [Text.Encoding]::UTF8)
    [void]$script:results.Add([pscustomobject]@{ Name = $entry.name; Passed = $passed; Failed = @($script:checks | Where-Object { -not $_.ok }).Count; Error = $errorText; Artifact = $file; LogBytes = $logBytes })
}

Write-Host ''
foreach ($result in $script:results) {
    $state = if ($result.Passed) { 'PASS' } else { 'FAIL' }
    $line = '{0,-9} {1,-10} log={2,6}B  {3}' -f $result.Name, $state, $result.LogBytes, $result.Artifact
    if ($result.Error) { $line += '  ' + $result.Error }
    Write-Host $line
}

$failed = @($script:results | Where-Object { -not $_.Passed })
$oversized = @($script:results | Where-Object { $_.LogBytes -gt $MaxLogBytes })
if ($oversized.Count -gt 0) {
    Write-Host ("Log volume exceeded {0} bytes: {1}" -f $MaxLogBytes, (($oversized | ForEach-Object { $_.Name }) -join ', '))
}
Write-Host ("Artifacts: {0}" -f $runDir)
if ($failed.Count -gt 0 -or $oversized.Count -gt 0) { exit 1 }
Write-Host 'All scenarios passed.'
exit 0
