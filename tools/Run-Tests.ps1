<#
.SYNOPSIS
    Runs every test project in the solution, with Olympus_2.Tests and Olympus.Sync.Tests split across several processes.

.DESCRIPTION
    Olympus_2.Tests and Olympus.Sync.Tests run one test at a time inside a process: their tests share static state
    (GlobalConfig, the SQLite path, Avalonia's UI thread). The sync tests host their service in the process, without a
    port. Each process gets its own data folder (TestEnvironment sets
    OLYMPUS_DATA_DIR to a fresh temp folder), so separate processes never see each other. This script lists the
    tests, deals them into -Shards groups of about equal run time (each of the two projects gets its share of the
    groups by its run time) and runs one xUnit process per group, while the other test projects run beside them.

    The unit dealt out is a test class; a class recorded as slow (over 15 s) is dealt out method by method, so no
    one class holds the whole run up. Run times come from Tests/test-timings.json (a class or method not in it
    counts as the median); refresh it with -UpdateTimings after adding many tests, or when one process keeps
    finishing well after the others (the summary line names the slowest).

    The tests run on the Release build by default: the simulation and image-analysis tests are numeric code that
    runs two to six times faster optimised. Plain `dotnet test Olympus_2.sln` still runs everything, one test at a
    time and on Debug (about 16 minutes).

.PARAMETER Shards
    How many processes run Olympus_2.Tests and Olympus.Sync.Tests together. Default: logical processors - 1, at least 2.

.PARAMETER Class
    Run only the test classes matching these wildcards (e.g. '*Shielding*'), in every test project.

.PARAMETER Configuration
    The build configuration whose test assemblies run. Default: Release.

.PARAMETER Build
    Build the solution in -Configuration first (otherwise the assemblies must already be built).

.PARAMETER UpdateTimings
    Write the measured run times back to Tests/test-timings.json (only after a full run with no failure).

.EXAMPLE
    ./tools/Run-Tests.ps1 -Build
.EXAMPLE
    ./tools/Run-Tests.ps1 -Class '*Shielding*'
#>
[CmdletBinding()]
param(
    [int]$Shards = [Math]::Max(2, [Environment]::ProcessorCount - 1),
    [string[]]$Class = @(),
    [string]$Configuration = 'Release',
    [switch]$Build,
    [switch]$UpdateTimings
)

$ErrorActionPreference = 'Stop'
# `powershell -File` passes 'a,b' as one string: split it.
$Class = @($Class | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$root = Split-Path -Parent $PSScriptRoot
$timingsFile = Join-Path $root 'Tests/test-timings.json'
$results = Join-Path $root 'artifacts/test-results'
$sharded = 'Olympus_2.Tests', 'Olympus.Sync.Tests'
$splitSeconds = 15.0
$clock = [Diagnostics.Stopwatch]::StartNew()

if ($Build) {
    & dotnet build (Join-Path $root 'Olympus_2.sln') -c $Configuration -nologo -v q '-clp:ErrorsOnly;Summary'
    if ($LASTEXITCODE -ne 0) { Write-Host 'Build failed.' -ForegroundColor Red; exit 1 }
}

# Runtime settings for the test processes (inherited by every one; they change no behaviour, only speed): no JIT
# profiling tier (it pays off only in long-running processes) and no background GC thread in each of the ~18
# processes, together about 20 % less CPU in a CPU-bound run; and a 64 MB first GC generation, so the UI tests'
# allocations stop the one test thread for a collection far less often (about 15 % off the run).
$env:DOTNET_TieredPGO = '0'
$env:DOTNET_gcConcurrent = '0'
$env:DOTNET_GCgen0size = '0x4000000'

if (Test-Path $results) { Remove-Item $results -Recurse -Force }
New-Item -ItemType Directory -Path $results | Out-Null

# Each test project's built assembly (an xUnit v3 test project builds a runnable assembly: `dotnet <dll>` runs it).
$assemblies = foreach ($project in Get-ChildItem (Join-Path $root 'Tests') -Filter *.csproj -Recurse -Depth 1) {
    $dll = Join-Path $project.DirectoryName "bin/$Configuration/net10.0/$($project.BaseName).dll"
    if (-not (Test-Path $dll)) { throw "Not built: $dll. Build first: dotnet build Olympus_2.sln -c $Configuration (or pass -Build)." }
    [pscustomobject]@{ Name = $project.BaseName; Dll = $dll }
}

function Start-TestProcess([string]$Name, [string]$Dll, [string[]]$Arguments) {
    # Arguments go in a response file (one per line): hundreds of filters would pass the command-line limit.
    $rsp = Join-Path $results "$Name.rsp"
    $all = @('-noLogo', '-noColor', '-reporter', 'quiet', '-xml', (Join-Path $results "$Name.xml")) + $Arguments
    [IO.File]::WriteAllLines($rsp, [string[]]$all)
    $env:OLYMPUS_WINDOWS_LEFT_OPEN = Join-Path $results "$Name.windows.txt"   # WindowsLeftOpen writes its counts there
    $process = Start-Process dotnet -ArgumentList "`"$Dll`" @@ `"$rsp`"" -NoNewWindow -PassThru `
        -RedirectStandardOutput (Join-Path $results "$Name.out.txt") -RedirectStandardError (Join-Path $results "$Name.err.txt")
    $null = $process.Handle   # keep the handle so ExitCode and the CPU time can be read after the process ends
    [pscustomobject]@{ Name = $Name; Process = $process }
}

# Test methods as 'Namespace.Class.Method' (one line per method; a theory's rows share one).
function Get-TestMethods([string]$Dll) {
    (& dotnet $Dll -noLogo -list methods) | Where-Object { $_ -match '^\S+\.\S+$' -and $_ -notmatch '^xUnit' }
}

function Test-Wanted([string]$ClassName) {
    if ($Class.Count -eq 0) { return $true }
    foreach ($pattern in $Class) { if ($ClassName -like $pattern) { return $true } }
    return $false
}

$running = [Collections.Generic.List[object]]::new()
$others = 0

# The other test projects: one process each, with their own parallel settings.
foreach ($a in $assemblies | Where-Object Name -notin $sharded) {
    if ($Class.Count -gt 0 -and -not (Get-TestMethods $a.Dll | Where-Object { Test-Wanted ($_ -replace '\.[^.]+$', '') })) { continue }
    $running.Add((Start-TestProcess $a.Name $a.Dll @($Class | ForEach-Object { '-class'; $_ })))
    $others++
}

# The sharded projects: units (a class, or a method of a class recorded as slow) dealt into groups of about equal time,
# longest first, each to the group with the least so far. Every filter is a -method filter: xUnit ANDs a -class
# filter with a -method one. 'Class.*' is the whole class ('Class.' then a method name: never another class).
$timings = @{}
if (Test-Path $timingsFile) {
    (Get-Content $timingsFile -Raw | ConvertFrom-Json).PSObject.Properties | ForEach-Object { $timings[$_.Name] = [double]$_.Value }
}
$known = @($timings.Values | Sort-Object)
$median = if ($known.Count) { $known[[int]($known.Count / 2)] } else { 1.0 }
$projects = @(foreach ($a in $assemblies | Where-Object Name -in $sharded) {
    $byClass = [ordered]@{}
    foreach ($m in Get-TestMethods $a.Dll) {
        $className = $m -replace '\.[^.]+$', ''
        if (-not (Test-Wanted $className)) { continue }
        if (-not $byClass.Contains($className)) { $byClass[$className] = [Collections.Generic.List[string]]::new() }
        $byClass[$className].Add($m)
    }
    if ($byClass.Count -eq 0) { continue }
    $units = @(foreach ($className in $byClass.Keys) {
        $methods = $byClass[$className]
        if (@($methods | Where-Object { $timings.ContainsKey($_) }).Count -gt 0) {
            foreach ($m in $methods) {
                [pscustomobject]@{ Filter = $m; Seconds = $(if ($timings.ContainsKey($m)) { $timings[$m] } else { $median }) }
            }
        }
        else {
            [pscustomobject]@{ Filter = "$className.*"; Seconds = $(if ($timings.ContainsKey($className)) { $timings[$className] } else { $median }) }
        }
    })
    [pscustomobject]@{ Name = $a.Name; Dll = $a.Dll; Classes = $byClass.Count; Units = $units; Groups = 1
        Seconds = [double]($units | Measure-Object Seconds -Sum).Sum }
})
# One group each, then each further group to the project whose groups are the longest (never more groups than units).
for ($n = $projects.Count; $n -lt $Shards; $n++) {
    $next = $projects | Where-Object { $_.Groups -lt $_.Units.Count } | Sort-Object { $_.Seconds / $_.Groups } -Descending | Select-Object -First 1
    if (-not $next) { break }
    $next.Groups++
}
foreach ($p in $projects) {
    $groups = @(for ($i = 0; $i -lt $p.Groups; $i++) { [pscustomobject]@{ Seconds = 0.0; Filters = [Collections.Generic.List[string]]::new() } })
    foreach ($u in $p.Units | Sort-Object Seconds -Descending) {
        # By count on a tie: units recorded at 0 s would all go to one group and leave others empty.
        $g = $groups | Sort-Object Seconds, { $_.Filters.Count } | Select-Object -First 1
        $g.Seconds += $u.Seconds
        $g.Filters.Add($u.Filter)
    }
    for ($i = 0; $i -lt $p.Groups; $i++) {
        if ($groups[$i].Filters.Count -eq 0) { continue }   # without a filter the process would run every test
        $running.Add((Start-TestProcess "$($p.Name).$($i + 1)" $p.Dll @($groups[$i].Filters | ForEach-Object { '-method'; $_ })))
    }
    Write-Host ("Running {0} classes of {1} in {2} process(es)" -f $p.Classes, $p.Name, $p.Groups)
}
Write-Host ("... plus {0} other test project(s) ({1})" -f $others, $Configuration)
if ($running.Count -eq 0) { Write-Host 'No test class matches.' -ForegroundColor Red; exit 1 }

foreach ($r in $running) { $r.Process.WaitForExit() }
$cpu = ($running | ForEach-Object { $_.Process.TotalProcessorTime.TotalSeconds } | Measure-Object -Sum).Sum

# Totals and failures from each process's XML report.
$passed = 0; $failed = 0; $skipped = 0; $crashed = @(); $slowest = @{}
$classSeconds = @{}; $methodSeconds = @{}
foreach ($r in $running) {
    $xmlPath = Join-Path $results "$($r.Name).xml"
    if (-not (Test-Path $xmlPath)) { $crashed += $r; continue }
    $xml = [xml](Get-Content $xmlPath -Raw)
    if ($r.Process.ExitCode -ne 0 -and $xml.SelectNodes('//test[@result="Fail"] | //errors/error').Count -eq 0) { $crashed += $r }
    $time = 0.0
    foreach ($assembly in $xml.SelectNodes('//assembly')) {
        # GetAttribute: an <errors> element beside the errors attribute would make $assembly.errors an array.
        $passed += [int]$assembly.GetAttribute('passed'); $failed += [int]$assembly.GetAttribute('failed')
        $skipped += [int]$assembly.GetAttribute('skipped'); $time += [double]$assembly.GetAttribute('time')
    }
    $slowest[$r.Name] = $time
    # Errors outside a test (a class's Dispose, a fixture, a collection) fail the run like a failed test.
    foreach ($e in $xml.SelectNodes('//errors/error')) {
        $failed++
        Write-Host "ERROR   $($e.GetAttribute('type')) $($e.GetAttribute('name'))" -ForegroundColor Red
        Write-Host ("  " + $e.SelectSingleNode('failure/message').InnerText)
        "$($e.SelectSingleNode('failure/stack-trace').InnerText)".Trim() -split "`n" | Select-Object -First 4 | ForEach-Object { Write-Host "    $($_.Trim())" }
    }
    foreach ($test in $xml.SelectNodes('//test')) {
        if (($r.Name -replace '\.\d+$', '') -in $sharded) {
            $type = $test.GetAttribute('type'); $seconds = [double]$test.GetAttribute('time')
            $classSeconds[$type] = [double]$classSeconds[$type] + $seconds
            $method = "$type.$($test.GetAttribute('method'))"
            $methodSeconds[$method] = [double]$methodSeconds[$method] + $seconds
        }
        if ($test.GetAttribute('result') -eq 'Fail') {
            Write-Host "FAILED  $($test.GetAttribute('name'))" -ForegroundColor Red
            Write-Host ("  " + $test.SelectSingleNode('failure/message').InnerText)
            "$($test.SelectSingleNode('failure/stack-trace').InnerText)".Trim() -split "`n" | Select-Object -First 4 | ForEach-Object { Write-Host "    $($_.Trim())" }
        }
    }
}
foreach ($r in $crashed | Select-Object -Unique) {
    $failed++
    Write-Host "PROCESS FAILED  $($r.Name) (exit code $($r.Process.ExitCode)); see artifacts/test-results/$($r.Name).out.txt" -ForegroundColor Red
    Get-Content (Join-Path $results "$($r.Name).out.txt"), (Join-Path $results "$($r.Name).err.txt") -ErrorAction SilentlyContinue |
        Select-Object -Last 15 | ForEach-Object { Write-Host "    $_" }
}

if ($UpdateTimings) {
    if ($Class.Count -gt 0 -or $failed -gt 0) { Write-Host 'Timings not updated: only a full run with no failure records them.' -ForegroundColor Yellow }
    else {
        # A class over the split limit is recorded method by method (and then dealt out that way).
        $entries = @{}
        foreach ($type in $classSeconds.Keys) {
            if ($classSeconds[$type] -le $splitSeconds) { $entries[$type] = $classSeconds[$type]; continue }
            foreach ($m in $methodSeconds.Keys | Where-Object { $_.StartsWith("$type.") -and $_.Substring($type.Length + 1) -notmatch '\.' }) {
                $entries[$m] = $methodSeconds[$m]
            }
        }
        $sorted = [ordered]@{}
        foreach ($name in $entries.Keys | Sort-Object) { $sorted[$name] = [Math]::Round($entries[$name], 2) }
        $sorted | ConvertTo-Json | Set-Content $timingsFile -Encoding utf8
        Write-Host "Updated Tests/test-timings.json ($($sorted.Count) entries)."
    }
}

$longest = $slowest.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 1
$colour = if ($failed -gt 0) { 'Red' } else { 'Green' }
Write-Host ("{0}: {1} passed, {2} failed, {3} skipped in {4:n0} s (slowest process: {5}, {6:n0} s)" -f `
    $(if ($failed -gt 0) { 'FAILED' } else { 'Passed' }), $passed, $failed, $skipped, $clock.Elapsed.TotalSeconds,
    $longest.Key, $longest.Value) -ForegroundColor $colour
Write-Host ("CPU time {0:n0} s over {1:n0} s ({2:n1} of {3} logical processors busy on average)" -f `
    $cpu, $clock.Elapsed.TotalSeconds, ($cpu / $clock.Elapsed.TotalSeconds), [Environment]::ProcessorCount)

# Windows that tests left open (closed after the test, WindowsLeftOpen): each one slows every later style or theme switch.
$left = @{}; $stuck = @{}
foreach ($file in Get-ChildItem $results -Filter '*.windows.txt') {
    foreach ($line in Get-Content $file.FullName) {
        $parts = $line -split "`t"
        if ($parts.Count -ne 3) { continue }
        $left[$parts[2]] = [int]$left[$parts[2]] + [int]$parts[0]
        if ([int]$parts[1] -gt 0) { $stuck[$parts[2]] = [int]$stuck[$parts[2]] + [int]$parts[1] }
    }
}
if ($left.Count -gt 0) {
    $worst = $left.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 10 | ForEach-Object { "$($_.Key -replace '^Olympus_2\.Tests\.', '') $($_.Value)" }
    Write-Host ("Windows left open by tests and closed for them: {0} in {1} classes. Worst: {2}" -f ($left.Values | Measure-Object -Sum).Sum, $left.Count, ($worst -join ', ')) -ForegroundColor Yellow
}
if ($stuck.Count -gt 0) { Write-Host "Windows that did not close: $(($stuck.GetEnumerator() | ForEach-Object { "$($_.Key) $($_.Value)" }) -join ', ')" -ForegroundColor Yellow }

# Backlog drift is a warning, never a test failure (see docs/backlog.md rule 6).
try {
    $drift = & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'Check-Backlog.ps1') 2>&1
    if ($drift -and -not ($drift -match '^Backlog: no drift')) { $drift | ForEach-Object { Write-Host "  $_" -ForegroundColor Yellow } }
} catch { Write-Host "Backlog check skipped: $($_.Exception.Message)" -ForegroundColor Yellow }
exit $(if ($failed -gt 0) { 1 } else { 0 })
