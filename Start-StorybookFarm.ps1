# Local DEVELOPMENT only. No builds, installs, policy changes, tasks or services.
[CmdletBinding()]
# $PSScriptRoot is empty when used as a parameter default under CmdletBinding in
# Windows PowerShell 5.1, so the root is resolved after binding instead.
param([string]$Root = '')

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function ConvertTo-WindowsArgument {
    param([AllowEmptyString()][string]$Value)
    # Start-Process joins ArgumentList on Windows PowerShell 5.1; quote each token.
    '"' + (($Value -replace '(\\*)"', '$1$1\"') -replace '(\\+)$', '$1$1') + '"'
}

function Write-LaunchLog {
    param([string]$Message)
    $line = '{0} {1}' -f [DateTime]::UtcNow.ToString('o'), $Message
    Write-Host $line
    if ($script:launchLog) {
        [IO.File]::AppendAllText($script:launchLog, $line + [Environment]::NewLine, [Text.Encoding]::UTF8)
    }
}

function Limit-LogFiles {
    param([string]$Directory, [int]$MaxBytes = 8388608, [int]$KeepDays = 7)
    # A long playtest writes one log per run, so without a cap LocalData slowly fills the disk.
    # Anything already over the cap keeps one rotated generation, and old logs age out by days.
    if (-not (Test-Path -LiteralPath $Directory)) { return }
    foreach ($file in @(Get-ChildItem -LiteralPath $Directory -Filter '*.log' -File -ErrorAction SilentlyContinue)) {
        if ($file.Length -le $MaxBytes) { continue }
        $rotated = $file.FullName + '.1'
        if (Test-Path -LiteralPath $rotated) { Remove-Item -LiteralPath $rotated -Force }
        Move-Item -LiteralPath $file.FullName -Destination $rotated -Force
    }
    $cutoff = [DateTime]::UtcNow.AddDays(-$KeepDays)
    foreach ($file in @(Get-ChildItem -LiteralPath $Directory -Filter '*.log*' -File -ErrorAction SilentlyContinue)) {
        if ($file.LastWriteTimeUtc -lt $cutoff) { Remove-Item -LiteralPath $file.FullName -Force -ErrorAction SilentlyContinue }
    }
}

function Get-PortListeners {
    # Do not suppress access/provider errors and accidentally treat the port as free.
    @(Get-NetTCPConnection -State Listen -ErrorAction Stop |
        Where-Object { $_.LocalPort -eq 5274 })
}

function Get-ServerIdentity {
    param([int]$ProcessId)
    Get-CimInstance -ClassName Win32_Process -Filter "ProcessId = $ProcessId" -ErrorAction Stop
}

function Assert-ExpectedServer {
    param($Identity, [string]$StartedUtc = '')
    # Start-Process appends one trailing space to the command line; that is not a mismatch.
    $actualCommandLine = if ($Identity) { ([string]$Identity.CommandLine).TrimEnd() } else { '' }
    if (-not $Identity -or
        $Identity.ExecutablePath -ine $script:dotnetPath -or
        ($actualCommandLine -cne $script:expectedCommandLine -and
         $actualCommandLine -cne $script:unquotedCommandLine)) {
        throw 'Server identity mismatch: executable / full DLL / command line not verified. Nothing was stopped.'
    }
    if ($StartedUtc -and $Identity.CreationDate.ToUniversalTime().ToString('o') -cne $StartedUtc) {
        throw 'Server PID has a different start time. Nothing was stopped.'
    }
}

function Assert-OwnedListeners {
    param([object[]]$Listeners, [int]$ProcessId)
    foreach ($listener in $Listeners) {
        if ($listener.OwningProcess -ne $ProcessId -or $listener.LocalAddress -ne '127.0.0.1') {
            throw "Port 5274 is occupied by an unverified or non-loopback listener (PID $($listener.OwningProcess), $($listener.LocalAddress)). Nothing was stopped."
        }
    }
}

function Wait-ServerHealthy {
    param([Diagnostics.Process]$ServerProcess)
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $lastFailure = 'No HTTP response.'
    while ($clock.Elapsed.TotalMilliseconds -lt 15000) {
        $ServerProcess.Refresh()
        if ($ServerProcess.HasExited) { throw 'Owned server exited before becoming healthy. See server stdout/stderr logs.' }
        $remaining = 15000 - [int]$clock.Elapsed.TotalMilliseconds
        if ($remaining -le 0) { break }
        $request = [Net.HttpWebRequest]::Create('http://127.0.0.1:5274/health')
        $request.Proxy = $null
        $request.AllowAutoRedirect = $false
        $request.KeepAlive = $false
        $request.Timeout = [Math]::Min(750, $remaining)
        $request.ReadWriteTimeout = $request.Timeout
        $response = $null
        try {
            $response = $request.GetResponse()
            $status = [int]$response.StatusCode
            if ($status -ge 200 -and $status -lt 300) { return }
            $lastFailure = "HTTP $status"
        }
        catch [Net.WebException] {
            $lastFailure = $_.Exception.Message
            if ($_.Exception.Response) { $_.Exception.Response.Close() }
        }
        finally {
            if ($response) { $response.Close() }
            $request.Abort()
        }
        $remaining = 15000 - [int]$clock.Elapsed.TotalMilliseconds
        if ($remaining -gt 0) { Start-Sleep -Milliseconds ([Math]::Min(200, $remaining)) }
    }
    throw "Server /health did not return HTTP 2xx within 15 seconds: $lastFailure Server was NOT killed; logs are retained."
}

$script:launchLog = $null
$mutex = $null
$locked = $false
$exitCode = 1
try {
    if ([string]::IsNullOrWhiteSpace($Root)) { $Root = $PSScriptRoot }
    if (-not [IO.Path]::IsPathRooted($Root)) { throw 'Root must be an absolute path.' }
    $Root = [IO.Path]::GetFullPath($Root)
    if (-not [IO.Directory]::Exists($Root)) { throw "Game root not found: $Root" }
    $dataPath = Join-Path $Root 'LocalData'
    [void][IO.Directory]::CreateDirectory($dataPath)
    $runId = [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfffZ') + '-' + [Guid]::NewGuid().ToString('N')
    $script:launchLog = Join-Path $dataPath "launcher-$runId.log"
    Write-LaunchLog "START development launch; root=$Root; launcherLog=$script:launchLog"

    $serverFolder = Join-Path $Root 'Server'
    $projects = @(Get-ChildItem -LiteralPath $serverFolder -Filter '*.csproj' -File)
    if ($projects.Count -ne 1) { throw "Expected exactly one Server/*.csproj in $serverFolder; found $($projects.Count)." }
    $dllPath = Join-Path $serverFolder ("bin\Release\net8.0\{0}.dll" -f $projects[0].BaseName)
    $playerPath = Join-Path $Root 'Artifacts\Windows\StorybookFarm.exe'
    Write-LaunchLog "Artifacts: server=$dllPath; player=$playerPath; save=$(Join-Path $dataPath 'farm.json')"
    if (-not [IO.File]::Exists($dllPath)) { throw "Server artifact missing: $dllPath. Build the server separately in Release/net8.0; this launcher never builds or installs." }
    if (-not [IO.File]::Exists($playerPath)) { throw "Windows player artifact missing: $playerPath. Build the Windows player separately; this launcher never builds or installs." }

    # A player build older than the client scripts silently runs old code: a change that never
    # compiled looks like a runtime bug or a dead server. Refuse and name the stale file.
    $clientAssembly = Join-Path $Root 'Artifacts\Windows\StorybookFarm_Data\Managed\StorybookFarm.Client.dll'
    $scriptFolder = Join-Path $Root 'Client\Assets\Scripts'
    if ([IO.File]::Exists($clientAssembly) -and [IO.Directory]::Exists($scriptFolder)) {
        $newestScript = Get-ChildItem -LiteralPath $scriptFolder -Recurse -Filter '*.cs' -File |
            Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
        $buildTime = [IO.File]::GetLastWriteTimeUtc($clientAssembly)
        if ($newestScript -and $newestScript.LastWriteTimeUtc -gt $buildTime) {
            throw ("Player build is stale: {0} was edited at {1:u} but the player was built at {2:u}. Rebuild the Windows player first; this launcher never builds." -f
                $newestScript.Name, $newestScript.LastWriteTimeUtc, $buildTime)
        }
        Write-LaunchLog "Client build is current; newest script=$($newestScript.Name) built=$($buildTime.ToString('o'))"
    }
    $dotnet = Get-Command 'dotnet.exe' -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $dotnet) { throw 'dotnet.exe was not found on PATH. Provide the .NET 8 runtime separately; nothing was installed.' }
    $script:dotnetPath = [IO.Path]::GetFullPath($dotnet.Source)
    $serverArguments = @($dllPath, '--urls', 'http://127.0.0.1:5274', "--Farm:SavePath=$(Join-Path $dataPath 'farm.json')")
    $quotedArguments = @($serverArguments | ForEach-Object { ConvertTo-WindowsArgument $_ })
    $script:expectedCommandLine = (ConvertTo-WindowsArgument $script:dotnetPath) + ' ' + ($quotedArguments -join ' ')
    $script:unquotedCommandLine = $script:dotnetPath + ' ' + ($quotedArguments -join ' ')

    # Serialize launches in this Windows session, including launches from another root.
    $mutex = [Threading.Mutex]::new($false, 'Local\StorybookFarm-Development-5274')
    try { $locked = $mutex.WaitOne(3000) }
    catch [Threading.AbandonedMutexException] { $locked = $true }
    if (-not $locked) { throw 'Another development launcher is busy. Lock wait exceeded 3 seconds; retry after it finishes.' }

    $statePath = Join-Path $dataPath 'server-process.json'
    $listeners = @(Get-PortListeners)
    $identity = $null
    if ([IO.File]::Exists($statePath)) {
        $saved = [IO.File]::ReadAllText($statePath) | ConvertFrom-Json
        $savedPid = 0
        if ($null -ne $saved.pid) { $savedPid = [int]$saved.pid }
        $savedIdentity = if ($savedPid -gt 0) { Get-ServerIdentity -ProcessId $savedPid } else { $null }
        if (-not $savedIdentity) {
            # A recorded PID that is no longer running is stale, not a safety risk: there is nothing
            # to stop, so the launch continues and the record is replaced below. Refusing forever
            # here left the game unlaunchable after any manual server stop.
            Write-LaunchLog "Ignoring stale server identity (PID $savedPid is not running); a fresh server will start."
            Remove-Item -LiteralPath $statePath -Force
        }
        else {
            if ($savedPid -le 0 -or [string]::IsNullOrWhiteSpace($saved.startedUtc) -or
                $saved.executablePath -ine $script:dotnetPath -or $saved.expectedDll -ine $dllPath -or
                (([string]$saved.commandLine).TrimEnd() -cne $script:expectedCommandLine -and
                 ([string]$saved.commandLine).TrimEnd() -cne $script:unquotedCommandLine)) {
                throw "Invalid or obsolete server identity state: $statePath. Inspect it before retrying; no process was stopped."
            }
            $identity = $savedIdentity
            Assert-ExpectedServer -Identity $identity -StartedUtc $saved.startedUtc
            if (([string]$identity.CommandLine).TrimEnd() -cne ([string]$saved.commandLine).TrimEnd()) {
                throw 'Live server command line differs from saved identity. Nothing was stopped.'
            }
            $state = $saved
        }
    }
    if ($identity) {
        Assert-OwnedListeners -Listeners $listeners -ProcessId ([int]$identity.ProcessId)
        $serverProcess = Get-Process -Id $identity.ProcessId
        Write-LaunchLog "Reusing verified server PID=$($identity.ProcessId); startedUtc=$($identity.CreationDate.ToUniversalTime().ToString('o')); state=$statePath"
    }
    else {
        if ($listeners.Count -gt 0) { throw 'Port 5274 is occupied but no saved live game-server identity was verified. Nothing was stopped.' }
    }

    $stdinPath = Join-Path $dataPath "stdin-$runId.empty"
    [IO.File]::WriteAllBytes($stdinPath, [byte[]]@())
    Write-LaunchLog "Non-TTY stdin=$stdinPath"
    if (-not $identity) {
        Limit-LogFiles -Directory $dataPath
        $stdoutPath = Join-Path $dataPath "server-$runId.stdout.log"
        $stderrPath = Join-Path $dataPath "server-$runId.stderr.log"
        Write-LaunchLog "Starting server; executable=$script:dotnetPath; stdout=$stdoutPath; stderr=$stderrPath; state=$statePath"
        $serverProcess = Start-Process -FilePath $script:dotnetPath -ArgumentList $quotedArguments -WorkingDirectory $Root -WindowStyle Hidden -RedirectStandardInput $stdinPath -RedirectStandardOutput $stdoutPath -RedirectStandardError $stderrPath -PassThru
        $identity = Get-ServerIdentity -ProcessId $serverProcess.Id
        Assert-ExpectedServer -Identity $identity
        # Persist identity only; no credentials, environment, or mutable configuration.
        $state = [ordered]@{
            pid = $serverProcess.Id
            startedUtc = $identity.CreationDate.ToUniversalTime().ToString('o')
            executablePath = $script:dotnetPath
            commandLine = $identity.CommandLine
            expectedDll = $dllPath
        }
        [IO.File]::WriteAllText($statePath, ($state | ConvertTo-Json), [Text.Encoding]::UTF8)
        Write-LaunchLog "Started server PID=$($serverProcess.Id); startedUtc=$($state.startedUtc)"
    }
    # Detect PID reuse between the identity query and acquiring the process handle.
    $currentIdentity = Get-ServerIdentity -ProcessId $serverProcess.Id
    Assert-ExpectedServer -Identity $currentIdentity -StartedUtc $state.startedUtc
    $null = $serverProcess.Handle
    Wait-ServerHealthy -ServerProcess $serverProcess
    $listeners = @(Get-PortListeners)
    Assert-OwnedListeners -Listeners $listeners -ProcessId $serverProcess.Id
    if ($listeners.Count -eq 0) { throw 'Server listener disappeared after the health check. No player was started.' }
    $currentIdentity = Get-ServerIdentity -ProcessId $serverProcess.Id
    Assert-ExpectedServer -Identity $currentIdentity -StartedUtc $state.startedUtc
    $serverProcess.Refresh()
    if ($serverProcess.HasExited) { throw 'Server exited after the health check. No player was started.' }
    Write-LaunchLog "HEALTHY http://127.0.0.1:5274/health; verified PID=$($serverProcess.Id)"

    $playerStdout = Join-Path $dataPath "player-$runId.stdout.log"
    $playerStderr = Join-Path $dataPath "player-$runId.stderr.log"
    Write-LaunchLog "Starting player=$playerPath; stdout=$playerStdout; stderr=$playerStderr"
    $player = Start-Process -FilePath $playerPath -WorkingDirectory ([IO.Path]::GetDirectoryName($playerPath)) -RedirectStandardInput $stdinPath -RedirectStandardOutput $playerStdout -RedirectStandardError $playerStderr -PassThru
    Write-LaunchLog "SUCCESS player PID=$($player.Id); independent server PID=$($serverProcess.Id). Closing the player does not stop the server."
    $exitCode = 0
}
catch {
    $failure = $_.Exception.Message
    try { Write-LaunchLog "FAILURE $failure" }
    catch { [Console]::Error.WriteLine("FAILURE $failure; launcher log could not be written: $($_.Exception.Message)") }
    [Console]::Error.WriteLine("StorybookFarm development launch failed: $failure")
}
finally {
    if ($locked) { $mutex.ReleaseMutex() }
    if ($mutex) { $mutex.Dispose() }
}
exit $exitCode
