[CmdletBinding()]
param(
    [ValidateRange(1, 20)][int]$Runs = 3,
    [string]$JdkHome = $env:JAVA_HOME,
    [string]$OutputDirectory,
    [string]$Baseline
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'Report.ps1')

function Test-ServerPort {
    $connection = [Net.Sockets.TcpClient]::new()
    try {
        return $connection.ConnectAsync('localhost', 5000).Wait(200) -and $connection.Connected
    } catch {
        return $false
    } finally {
        $connection.Dispose()
    }
}

function Measure-Run([int]$run) {
    $directory = Join-Path $OutputDirectory "Hard-$run"
    New-Item -ItemType Directory -Path $directory | Out-Null
    $serverLog = Join-Path $directory 'server.log'
    $clientLog = Join-Path $directory 'client.log'
    $samples = [Collections.Generic.List[object]]::new()
    $server = $null
    $client = $null
    try {
        if (Test-ServerPort) { throw 'Port 5000 is already in use. Close the other server and rerun.' }
        $server = Start-Process $dotnet -ArgumentList ('"{0}"' -f $serverDll) -WorkingDirectory $serverDirectory -WindowStyle Hidden -PassThru -RedirectStandardOutput $serverLog -RedirectStandardError (Join-Path $directory 'server.err')
        $serverStart = ([DateTimeOffset]$server.StartTime).ToUnixTimeMilliseconds()
        $watch = [Diagnostics.Stopwatch]::StartNew()
        while (!(Select-String -LiteralPath $serverLog -Pattern 'Now listening on: http://localhost:5000' -SimpleMatch -Quiet) -or !(Test-ServerPort)) {
            if ($server.HasExited -or $watch.Elapsed.TotalSeconds -gt 15) {
                throw "Server failed to start. Check $directory."
            }
            Start-Sleep -Milliseconds 25
        }
        $client = Start-Process $java -ArgumentList ('-cp "{0};{1}" ClientProbe Hard' -f $classes, $resources) -WindowStyle Normal -PassThru -RedirectStandardOutput $clientLog -RedirectStandardError (Join-Path $directory 'client.err')
        # Keep the process handle open so Windows PowerShell can read the exit code.
        $null = $client.Handle
        $clientStart = ([DateTimeOffset]$client.StartTime).ToUnixTimeMilliseconds()

        $joined = $false
        $watch.Restart()
        while (!$client.HasExited) {
            if ($watch.Elapsed.TotalSeconds -gt 60 -or $server.HasExited) {
                throw "The benchmark timed out or the server stopped. Check $directory."
            }
            $client.Refresh()
            try {
                $sample = [pscustomobject]@{
                    TimeMs = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
                    CpuMs = $client.TotalProcessorTime.TotalMilliseconds
                    WorkingSetBytes = $client.WorkingSet64
                    PrivateBytes = $client.PrivateMemorySize64
                    Phase = ''
                }
            } catch {
                if (!$client.HasExited) { throw }
                break
            }
            $samples.Add($sample)
            if (!$joined) { $joined = Select-String -LiteralPath $clientLog -Pattern ',joined,' -SimpleMatch -Quiet }
            if ($joined) { Start-Sleep -Milliseconds 200 } else { Start-Sleep -Milliseconds 35 }
        }
        $client.WaitForExit()
        $exitCode = $client.ExitCode
        if ($null -ne $exitCode -and $exitCode -ne 0) {
            throw "Client workload exited with code $exitCode. Check $(Join-Path $directory 'client.err')."
        }

        $events = @(Get-Content -LiteralPath $clientLog | Where-Object { $_ -match '^\d{13},' } |
            ConvertFrom-Csv -Header TimeMs,Event,Details)
        $processMarker = @($events | Where-Object Event -eq 'process')
        if ($processMarker.Count -ne 1 -or [long]$processMarker[0].Details -ne $client.Id) {
            throw "The sampled process is not the client JVM. Check $clientLog and -JdkHome."
        }
        $marks = @{}
        foreach ($event in $events) {
            if ($event.Event -ne 'heap') { $marks[$event.Event] = [long]$event.TimeMs }
        }
        foreach ($name in 'menu', 'play', 'joined', 'active', 'done') {
            if (!$marks.ContainsKey($name)) { throw "Missing $name milestone in $clientLog." }
        }
        function Get-Phase([long]$time) {
            if ($time -lt $marks.joined) { return 'Startup' }
            if ($time -lt ($marks.joined + 5000)) { return 'Warmup' }
            if ($time -lt $marks.active) { return 'Idle' }
            if ($time -lt $marks.done) { return 'Active' }
            return 'Finished'
        }
        foreach ($sample in $samples) { $sample.Phase = Get-Phase $sample.TimeMs }
        $heap = @($events | Where-Object Event -eq 'heap' | ForEach-Object {
            $bytes, $health, $enemies = $_.Details -split ' '
            [pscustomobject]@{
                TimeMs = [long]$_.TimeMs; Phase = Get-Phase ([long]$_.TimeMs)
                UsedBytes = [long]$bytes; Health = [int]$health; Enemies = [int]$enemies
            }
        })
        $samples | Export-Csv (Join-Path $directory 'process.csv') -NoTypeInformation -Encoding UTF8
        $heap | Export-Csv (Join-Path $directory 'heap.csv') -NoTypeInformation -Encoding UTF8
        return [pscustomobject]@{
            Run = $run
            StartupMs = @{
                Menu = $marks.menu - $clientStart; Join = $marks.joined - $marks.play
                Client = $marks.joined - $clientStart; Full = $marks.joined - $serverStart
            }
            Phases = Get-PhaseMetrics $samples $heap $logicalProcessors
        }
    } finally {
        foreach ($process in @($client, $server)) {
            if ($null -ne $process -and !$process.HasExited) {
                Stop-Process -Id $process.Id -ErrorAction SilentlyContinue
                $null = $process.WaitForExit(5000)
            }
        }
    }
}

$repository = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$dotnet = (Get-Command dotnet.exe -CommandType Application).Source
if ($JdkHome) {
    $java = Join-Path $JdkHome 'bin\java.exe'
} else {
    $java = (Get-Command java.exe -CommandType Application).Source
}
if (!(Test-Path -LiteralPath $java)) { throw "Java executable not found: $java" }
$javaSettings = [Diagnostics.ProcessStartInfo]::new($java, '-XshowSettings:properties -version')
$javaSettings.UseShellExecute = $false
$javaSettings.CreateNoWindow = $true
$javaSettings.RedirectStandardError = $true
$javaInspection = [Diagnostics.Process]::Start($javaSettings)
try {
    $properties = $javaInspection.StandardError.ReadToEnd()
    $javaInspection.WaitForExit()
    if ($javaInspection.ExitCode -ne 0) { throw "Could not read the JVM settings: $properties" }
} finally {
    $javaInspection.Dispose()
}
$resolvedJdkHome = [regex]::Match($properties, '(?m)^\s*java\.home\s*=\s*(.+)$').Groups[1].Value.Trim()
if (!$resolvedJdkHome) { throw 'Java did not report its installation directory.' }
$java = Join-Path $resolvedJdkHome 'bin\java.exe'
$javac = Join-Path $resolvedJdkHome 'bin\javac.exe'
if (!(Test-Path -LiteralPath $java) -or !(Test-Path -LiteralPath $javac)) {
    throw 'Set -JdkHome to a JDK 17+ installation containing javac.exe and java.exe.'
}
if (!$OutputDirectory) {
    $OutputDirectory = Join-Path $PSScriptRoot ('target\results\' + [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfffZ'))
}
$OutputDirectory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
if (Test-Path -LiteralPath $OutputDirectory) { throw "Output directory already exists: $OutputDirectory" }
$classes = Join-Path $OutputDirectory 'classes'
$serverDirectory = Join-Path $repository 'Server'
$serverBuild = Join-Path $OutputDirectory 'server'
$serverDll = Join-Path $serverBuild 'Server.dll'
$resources = Join-Path $repository 'Client\src\main\resources'
$sources = @(Get-ChildItem (Join-Path $repository 'Client\src\main\java') -Recurse -Filter '*.java' |
    Select-Object -ExpandProperty FullName)
$logicalProcessors = [Environment]::ProcessorCount
$windows = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
$metadata = [ordered]@{
    Scenario = 'v1: one local client, Standard theme, 5 s warmup, 15 s idle, 20 s active'
    ProbeSha256 = (Get-FileHash (Join-Path $PSScriptRoot 'ClientProbe.java')).Hash
    WindowsBuild = "$($windows.CurrentBuild).$($windows.UBR)"
    Cpu = (Get-ItemProperty 'HKLM:\HARDWARE\DESCRIPTION\System\CentralProcessor\0').ProcessorNameString
    LogicalProcessors = $logicalProcessors
    Jdk = (& $javac -version | Out-String).Trim()
    DotnetSdk = (& $dotnet --version | Out-String).Trim()
    Dotnet9Runtimes = (@(& $dotnet --list-runtimes | Where-Object { $_ -match '^Microsoft\.(NETCore|AspNetCore)\.App 9\.' } | ForEach-Object { ($_ -split ' ')[0..1] -join ' ' }) -join '; ')
}
$baselineRows = @()
if ($Baseline) {
    $baselineMetadata = Get-Content -LiteralPath (Join-Path $Baseline 'environment.json') -Raw | ConvertFrom-Json
    foreach ($key in $metadata.Keys) {
        if ([string]$metadata[$key] -ne [string]$baselineMetadata.$key) { throw "Baseline differs in $key. Use a baseline from the same benchmark setup." }
    }
    $baselineRows = @(Import-Csv -LiteralPath (Join-Path $Baseline 'summary.csv') | Where-Object Arena -eq 'Hard')
    if (!$baselineRows.Count) {
        throw 'The baseline has no Hard measurements.'
    }
}
if (Test-ServerPort) { throw 'Port 5000 is already in use. Close the other server and rerun.' }
$null = New-Item -ItemType Directory -Path $classes -Force
$metadata | ConvertTo-Json | Set-Content (Join-Path $OutputDirectory 'environment.json') -Encoding UTF8

Write-Host "Building Release server and Java client. Results: $OutputDirectory"
$previousDotnetHome = $env:DOTNET_CLI_HOME
$previousTelemetry = $env:DOTNET_CLI_TELEMETRY_OPTOUT
$env:DOTNET_CLI_HOME = (New-Item -Force -ItemType Directory -Path (Join-Path $serverDirectory 'obj\client-benchmark-cli')).FullName
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
try {
    & $dotnet build (Join-Path $serverDirectory 'Server.csproj') -c Release --output $serverBuild -p:NuGetAudit=false
    if ($LASTEXITCODE -ne 0) { throw 'Server build failed.' }
} finally {
    $env:DOTNET_CLI_HOME = $previousDotnetHome
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = $previousTelemetry
}
& $javac --release 17 -encoding UTF-8 -d $classes @sources (Join-Path $PSScriptRoot 'ClientProbe.java')
if ($LASTEXITCODE -ne 0) { throw 'Java build failed.' }
Start-Sleep -Seconds 2

$results = [Collections.Generic.List[object]]::new()
try {
    for ($run = 1; $run -le $Runs; $run++) {
        Write-Host "Measuring Hard (run $run of $Runs). Leave the game window focused."
        $results.Add((Measure-Run $run))
    }
} finally {
    Write-Results $results.ToArray() $baselineRows $OutputDirectory $Runs
}
