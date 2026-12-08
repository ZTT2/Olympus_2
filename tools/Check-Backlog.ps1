<#
.SYNOPSIS
    Flags docs/backlog.md entries whose status has fallen behind master.

.DESCRIPTION
    Two kinds of drift are reported:
      * ARCHIVE  - "Status: fixed (<hash>)" and that commit is on master. Fixed and
                   merged entries belong in docs/backlog-archive.md.
      * STALE    - an inbox/open/planned/in-progress entry, and master has a commit
                   that names the entry's ID, changes more than the backlog files,
                   and is newer than the entry's Status line. The fix may be in.
    A "fixed (<hash>)" whose hash is not on master is reported as a NOTE.

    The check is read-only. Run-Tests.ps1 prints its findings as a warning; pass
    -Strict to make findings fail (exit 1).

.EXAMPLE
    powershell -NoProfile -File tools/Check-Backlog.ps1
.EXAMPLE
    powershell -NoProfile -File tools/Check-Backlog.ps1 -Ref master -Strict
#>
param(
    [string]$Ref = '',
    [switch]$Strict
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$backlog = Join-Path $repo 'docs/backlog.md'
Push-Location $repo
try {
    if (-not $Ref) {
        $Ref = 'master'
        git rev-parse --verify --quiet origin/master *> $null
        if ($LASTEXITCODE -eq 0) { $Ref = 'origin/master' }
    }

    $lines = [IO.File]::ReadAllText($backlog, [Text.Encoding]::UTF8) -split "`r?`n"
    $entries = @()
    $current = $null
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        if ($line -cmatch '^## ') { $current = $null; continue }
        if ($line -cmatch '^### ([A-Z]{3}-\d{3})\b') {
            $current = [pscustomobject]@{ Id = $Matches[1]; Title = $line.Substring(4).Trim(); Status = $null; Start = $i + 1; End = $i + 1 }
            $entries += $current
            continue
        }
        if (-not $current) { continue }
        if ($line.Trim()) { $current.End = $i + 1 }
        if (-not $current.Status -and $line -cmatch '^- Status:\s*(.+)$') { $current.Status = $Matches[1].Trim() }
    }

    $findings = @()
    $notes = @()
    foreach ($e in $entries) {
        if (-not $e.Status -or $e.Status.Contains(' | ')) { continue }   # no status, or the format example
        if ($e.Status -cmatch '^fixed \(([0-9a-f]{7,40})\)') {
            $hash = $Matches[1]
            git merge-base --is-ancestor $hash $Ref 2> $null
            if ($LASTEXITCODE -eq 0) { $findings += "ARCHIVE  $($e.Id): fixed in $hash, which is on $Ref. Move it to backlog-archive.md."; continue }
            # A squash merge leaves the branch commit off master but quotes its subject.
            $subject = git log -1 --format=%s $hash 2> $null
            $squash = $null
            if ($LASTEXITCODE -eq 0 -and $subject) {
                $squash = git log $Ref -1 -F "--grep=$($subject.Substring(0, [Math]::Min(60, $subject.Length)))" --format=%h 2> $null
            }
            if ($squash) { $findings += "ARCHIVE  $($e.Id): fixed in $hash, squashed into $squash on $Ref. Move it to backlog-archive.md." }
            else { $notes += "NOTE     $($e.Id): fixed in $hash, which is not on $Ref yet." }
            continue
        }
        if ($e.Status -cmatch '^fixed\b') { $findings += "ARCHIVE? $($e.Id): fixed with no commit hash ($($e.Status)). Check it is on $Ref and archive it."; continue }
        if ($e.Status -cnotmatch '^(inbox|open|planned|in-progress)\b') { continue }

        # When was the entry last touched? Uncommitted edits count as now.
        $since = 0
        $blame = git blame --porcelain -L "$($e.Start),$($e.End)" -- docs/backlog.md 2> $null
        foreach ($b in $blame) { if ($b -match '^committer-time (\d+)' -and [long]$Matches[1] -gt $since) { $since = [long]$Matches[1] } }
        if (-not $since -or ($blame -match '^0{40} ')) { $since = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds() }

        $log = git log $Ref -F "--grep=$($e.Id)" --format='@%h %ct %s' --name-only 2> $null
        $commit = $null
        $hits = @()
        foreach ($l in @($log) + '@') {
            if ($l -like '@*') {
                if ($commit -and $commit.Time -gt $since -and ($commit.Files | Where-Object { $_ -notlike 'docs/backlog*' })) { $hits += $commit }
                if ($l -match '^@(\S+) (\d+) (.*)$') { $commit = [pscustomobject]@{ Hash = $Matches[1]; Time = [long]$Matches[2]; Subject = $Matches[3]; Files = @() } }
                else { $commit = $null }
            } elseif ($commit -and $l.Trim()) { $commit.Files += $l.Trim() }
        }
        if ($hits) {
            $newest = $hits[0]
            $findings += "STALE    $($e.Id) ($($e.Status)): $($hits.Count) newer commit(s) on $Ref name it, latest $($newest.Hash) `"$($newest.Subject)`". Update its Status or Notes."
        }
    }

    if (-not $findings -and -not $notes) { Write-Host "Backlog: no drift against $Ref."; exit 0 }
    $findings + $notes | ForEach-Object { Write-Host $_ }
    if ($findings) { Write-Host "Backlog: $($findings.Count) entr$(if ($findings.Count -eq 1) { 'y' } else { 'ies' }) behind $Ref." }
    exit $(if ($Strict -and $findings) { 1 } else { 0 })
}
finally { Pop-Location }
