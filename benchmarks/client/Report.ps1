function Get-Median([double[]]$values) {
    if (!$values.Count) { throw 'Cannot calculate a median without measurements.' }
    $sorted = @($values | Sort-Object)
    $middle = [int][math]::Floor($sorted.Count / 2)
    if ($sorted.Count % 2) { return $sorted[$middle] }
    return ($sorted[$middle - 1] + $sorted[$middle]) / 2
}

function Format-Number([double]$value, [string]$format = '0.00') {
    return $value.ToString($format, [Globalization.CultureInfo]::InvariantCulture)
}

function Get-PhaseMetrics($samples, $heap, [int]$logicalProcessors) {
    $metrics = @{}
    foreach ($phase in 'Startup', 'Idle', 'Active') {
        $rows = @($samples | Where-Object { $_.Phase -eq $phase -and $_.WorkingSetBytes -gt 0 })
        if ($rows.Count -lt 2 -or $rows[-1].TimeMs -le $rows[0].TimeMs) {
            throw "Insufficient client process samples in $phase."
        }
        $metrics[$phase] = @{
            Cpu = ($rows[-1].CpuMs - $rows[0].CpuMs) * 100 /
                (($rows[-1].TimeMs - $rows[0].TimeMs) * $logicalProcessors)
            WorkingSet = (Get-Median $rows.WorkingSetBytes) / 1MB
            PeakWorkingSet = ($rows.WorkingSetBytes | Measure-Object -Maximum).Maximum / 1MB
            Private = (Get-Median $rows.PrivateBytes) / 1MB
        }
        if ($phase -ne 'Startup') {
            $heapRows = @($heap | Where-Object Phase -eq $phase)
            if (!$heapRows.Count) { throw "Missing JVM heap samples in $phase." }
            $metrics[$phase].PeakHeap = ($heapRows.UsedBytes | Measure-Object -Maximum).Maximum / 1MB
        }
    }
    return $metrics
}

function Write-Results($results, $baselineRows, [string]$directory, [int]$requested) {
    $summary = [Collections.Generic.List[object]]::new()
    $runs = [Collections.Generic.List[object]]::new()
    $lines = [Collections.Generic.List[string]]::new()
    $lines.AddRange([string[]]@(
        '# Bomberman Hard arena benchmark', '',
        "Completed runs: $($results.Count)/$requested.",
        'One local client, Standard theme, 5 s warmup, 15 s idle, 20 s moving and placing one bomb.',
        'CPU is the percentage of available logical processors. RAM is the client working set. Private memory is committed private memory.',
        'Values are medians across completed runs unless marked peak. Peaks are the highest observed samples.', '',
        '| Metric | Current | Baseline | Change |',
        '|---|---:|---:|---:|'
    ))
    if ($results.Count) {
        $statistics = [ordered]@{
            'Client to menu (ms)' = Get-Median @($results | ForEach-Object { $_.StartupMs.Menu })
            'Play to joined arena (ms)' = Get-Median @($results | ForEach-Object { $_.StartupMs.Join })
            'Client to joined arena (ms)' = Get-Median @($results | ForEach-Object { $_.StartupMs.Client })
            'Server launch to joined arena (ms)' = Get-Median @($results | ForEach-Object { $_.StartupMs.Full })
        }
        foreach ($phase in 'Startup', 'Idle', 'Active') {
            $values = @($results | ForEach-Object { $_.Phases[$phase] })
            $statistics["$phase CPU (%)"] = Get-Median @($values | ForEach-Object { $_.Cpu })
            if ($phase -ne 'Startup') {
                $statistics["$phase RAM (MiB)"] = Get-Median @($values | ForEach-Object { $_.WorkingSet })
                $statistics["$phase private memory (MiB)"] = Get-Median @($values | ForEach-Object { $_.Private })
                $statistics["$phase peak Java heap (MiB)"] = ($values | ForEach-Object { $_.PeakHeap } | Measure-Object -Maximum).Maximum
            }
            $statistics["$phase peak RAM (MiB)"] = ($values | ForEach-Object { $_.PeakWorkingSet } | Measure-Object -Maximum).Maximum
        }
        foreach ($metric in $statistics.Keys) {
            $current = Format-Number $statistics[$metric]
            $reference = @($baselineRows | Where-Object Metric -eq $metric)
            $baselineValue = '-'
            $change = '-'
            if ($reference.Count -eq 1) {
                $baselineValue = $reference[0].Value
                $difference = [double]$current - [double]$baselineValue
                $change = Format-Number $difference '+0.00;-0.00;0.00'
                if ($metric.EndsWith('CPU (%)')) { $change += ' pp' }
            }
            $summary.Add([pscustomobject]@{
                Arena = 'Hard'; Runs = $results.Count; Metric = $metric
                Value = $current; BaselineValue = $baselineValue; Change = $change
            })
            $lines.Add("| $metric | $current | $baselineValue | $change |")
        }
    }

    $lines.AddRange([string[]]@(
        '', '## Individual runs', '',
        '| Run | Full startup (ms) | Idle CPU (%) | Idle RAM (MiB) | Active CPU (%) | Active RAM (MiB) | Active peak RAM (MiB) |',
        '|---:|---:|---:|---:|---:|---:|---:|'
    ))
    foreach ($result in $results) {
        $row = [pscustomobject]@{
            Run = $result.Run
            StartupMs = $result.StartupMs.Full
            IdleCpuPercent = Format-Number $result.Phases.Idle.Cpu
            IdleRamMiB = Format-Number $result.Phases.Idle.WorkingSet
            ActiveCpuPercent = Format-Number $result.Phases.Active.Cpu
            ActiveRamMiB = Format-Number $result.Phases.Active.WorkingSet
            ActivePeakRamMiB = Format-Number $result.Phases.Active.PeakWorkingSet
        }
        $runs.Add($row)
        $lines.Add("| $($row.Run) | $($row.StartupMs) | $($row.IdleCpuPercent) | $($row.IdleRamMiB) | $($row.ActiveCpuPercent) | $($row.ActiveRamMiB) | $($row.ActivePeakRamMiB) |")
    }
    $lines.AddRange([string[]]@(
        '', 'See environment.json for the machine and toolchain.'
    ))
    $summary.ToArray() | Export-Csv (Join-Path $directory 'summary.csv') -NoTypeInformation -Encoding UTF8
    $runs.ToArray() | Export-Csv (Join-Path $directory 'runs.csv') -NoTypeInformation -Encoding UTF8
    $lines.ToArray() | Set-Content (Join-Path $directory 'results.md') -Encoding UTF8
    Write-Host "Tables: $(Join-Path $directory 'results.md')"
}
