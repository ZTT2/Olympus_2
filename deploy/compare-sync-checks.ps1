# Compares Olympus sync check files (D236, deploy/pilot.md): two laptops' "Save Sync Check..." files and the service's
# sync-check-server.txt. The first file is the reference; every other file is compared with it.
#   powershell -NoProfile -ExecutionPolicy Bypass -File deploy/compare-sync-checks.ps1 server.txt laptop1.txt laptop2.txt
# Prints, for each pair, the records only one side holds and those both hold with different contents, and writes them to
# sync-check-differences.csv beside the first file. Exit code 0 when every file matches the first, 1 when not, 2 on bad input.
param([Parameter(Mandatory = $true, ValueFromRemainingArguments = $true)][string[]] $Files)

$header = '# Olympus sync check 1'

# A cell a spreadsheet would read as a formula (a device name is typed by a person) starts with a quote mark.
function Protect-Cell([string] $text) { if ($text.Length -gt 0 -and '=+-@'.Contains($text[0]) -or $text -match "^[`t`r]") { "'$text" } else { $text } }

function Read-SyncCheck([string] $path) {
    $lines = Get-Content -LiteralPath $path -Encoding UTF8
    if ($lines.Count -eq 0 -or $lines[0] -ne $header) { throw "$path is not an Olympus sync check file." }
    $source = ($lines | Where-Object { $_ -like '# source: *' } | Select-Object -First 1) -replace '^# source: ', ''
    $records = @{}
    foreach ($line in $lines) {
        if ($line.Length -eq 0 -or $line.StartsWith('#')) { continue }
        $parts = $line.Split("`t")
        if ($parts.Count -ne 3) { throw "${path}: '$line' is not 'table, Uid, hash'." }
        $records["$($parts[0])`t$($parts[1])"] = $parts[2]
    }
    [pscustomobject]@{ Path = $path; Source = $(if ($source) { $source } else { Split-Path $path -Leaf }); Records = $records }
}

if ($Files.Count -lt 2) { Write-Host 'Give at least two sync check files.'; exit 2 }
try { $checks = $Files | ForEach-Object { Read-SyncCheck $_ } } catch { Write-Host $_.Exception.Message; exit 2 }

$reference = $checks[0]
$rows = New-Object System.Collections.Generic.List[object]
$allSame = $true
foreach ($other in $checks | Select-Object -Skip 1) {
    $onlyFirst = 0; $onlySecond = 0; $different = 0
    foreach ($key in $reference.Records.Keys) {
        if (-not $other.Records.ContainsKey($key)) { $onlyFirst++; $kind = "only on $($reference.Source)" }
        elseif ($other.Records[$key] -ne $reference.Records[$key]) { $different++; $kind = 'different' }
        else { continue }
        $table, $uid = $key.Split("`t")
        $rows.Add([pscustomobject]@{ Compared = (Protect-Cell "$($reference.Source) / $($other.Source)"); Difference = (Protect-Cell $kind); Table = $table; Uid = $uid })
    }
    foreach ($key in $other.Records.Keys) {
        if ($reference.Records.ContainsKey($key)) { continue }
        $onlySecond++
        $table, $uid = $key.Split("`t")
        $rows.Add([pscustomobject]@{ Compared = (Protect-Cell "$($reference.Source) / $($other.Source)"); Difference = (Protect-Cell "only on $($other.Source)"); Table = $table; Uid = $uid })
    }
    $same = ($onlyFirst + $onlySecond + $different) -eq 0
    if (-not $same) { $allSame = $false }
    Write-Host ("{0} ({1} records) and {2} ({3} records): {4}" -f $reference.Source, $reference.Records.Count, $other.Source, $other.Records.Count,
        $(if ($same) { 'the same' } else { "$onlyFirst only on the first, $onlySecond only on the second, $different different" }))
}

$csv = Join-Path (Split-Path (Resolve-Path -LiteralPath $Files[0]) -Parent) 'sync-check-differences.csv'
if ($rows.Count -gt 0) {
    $rows | Sort-Object Compared, Table, Uid | Export-Csv -LiteralPath $csv -NoTypeInformation -Encoding UTF8
    Write-Host "The differences are in $csv. A client installation holds only its sites: compare it with the server for those only."
}
if ($allSame) { exit 0 } else { exit 1 }
