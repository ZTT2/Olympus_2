# Puts a new Olympus version on the update feed (D340, docs/updater-plan.md). Windows, win-x64, channel "win".
#
#   .\Packaging\release.ps1                    # build, pack and upload <Version> from Olympus_2.csproj
#   .\Packaging\release.ps1 -DryRun            # build and pack only; nothing is uploaded
#   .\Packaging\release.ps1 -SmokeTest         # also run the packed app's smoke test first; a failure stops the upload (B3.14)
#   .\Packaging\release.ps1 -Channel pilot     # to the pilot channel ("win-pilot") only (B3.12)
#   .\Packaging\release.ps1 -Promote           # the pilot's <Version> to everyone, same files, no rebuild (B3.12)
#   .\Packaging\release.ps1 -ShowPlan          # print what a run would do and stop: no build, no network
#
# Needs: the .NET SDK, the AWS CLI signed in as the "olympus" profile (aws sso login --profile olympus), and the
# vpk tool (installed below if missing). Every installed Olympus finds the new version within 4 hours, or at its
# next start, downloads it and installs it when it exits.
param(
    [switch]$DryRun,
    [string]$AwsProfile = "olympus",
    [ValidateSet("everyone", "pilot")]
    [string]$Channel = "everyone",
    [switch]$Promote,
    [switch]$SmokeTest,
    [switch]$ShowPlan
)
$ErrorActionPreference = "Stop"

$VpkVersion = "1.2.161"   # keep equal to the Velopack package in Directory.Packages.props
$Feed = "https://olympus-updates-369523796343.s3.us-east-2.amazonaws.com"   # = AppUpdates.FeedUrl
$Bucket = "olympus-updates-369523796343"
$Rid = "win-x64"
$BaseChannel = "win"
$PilotChannel = "$BaseChannel-pilot"   # = AppUpdateSettings.PilotSuffix
if ($Promote -and $Channel -eq "pilot") { throw "-Promote puts the pilot version on everyone's channel; leave out -Channel pilot." }
$FeedChannel = if ($Channel -eq "pilot") { $PilotChannel } else { $BaseChannel }

$Root = Split-Path -Parent $PSScriptRoot
$Project = Join-Path $Root "Olympus_2.csproj"
$Work = Join-Path $Root "artifacts\release-$FeedChannel"
$Publish = Join-Path $Work "publish"
$Releases = Join-Path $Work "releases"
# -Promote packs the pilot run's publish folder again (same files), kept in its own work folder.
$PilotPublish = Join-Path (Join-Path $Root "artifacts\release-$PilotChannel") "publish"
$PackDir = if ($Promote) { $PilotPublish } else { $Publish }

function Invoke-Checked([string]$What, [scriptblock]$Command) {
    & $Command
    if ($LASTEXITCODE -ne 0) { throw "$What failed (exit code $LASTEXITCODE)" }
}

function Get-FeedIndex([string]$Name) {
    try { return Invoke-RestMethod "$Feed/releases.$Name.json" }
    catch { return $null }
}

$Version = ([xml](Get-Content $Project)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not $Version) { throw "No <Version> in Olympus_2.csproj" }
Write-Host "==> Olympus $Version for $Rid (channel $FeedChannel)"

if ($ShowPlan) {
    Write-Host "    feed index:  $Feed/releases.$FeedChannel.json"
    Write-Host "    work folder: $Work"
    if ($Promote) { Write-Host "    promote:     pack $PackDir again (no build); needs $Version on releases.$PilotChannel.json" }
    else { Write-Host "    build:       dotnet publish -c Release -r $Rid --self-contained -o $Publish" }
    Write-Host "    pack:        vpk pack --channel $FeedChannel --packDir $PackDir --outputDir $Releases"
    if ($SmokeTest) { Write-Host "    smoke test:  Olympus-$FeedChannel-Portable.zip, Olympus_2.exe --smoke-test $(Join-Path $Work 'smoke')" }
    if ($DryRun) { Write-Host "    upload:      none (dry run)" }
    else { Write-Host "    upload:      s3://$Bucket (profile $AwsProfile): packages and Olympus-$FeedChannel-*, then the index files" }
    return
}

if (-not $Promote -and (Get-Process | Where-Object { $_.ProcessName -eq 'Olympus_2' -and $_.Path -like "$Root\*" })) {
    throw "Olympus from this checkout is running; close it first (it locks the build output)."
}

# 1. Stop when the feed already has this version: Velopack never installs the same version twice.
$index = Get-FeedIndex $FeedChannel
if (-not $index) { Write-Host "    No releases.$FeedChannel.json on the feed yet: this is the first version." }
if ($index -and ($index.Assets | Where-Object { $_.Version -eq $Version })) {
    throw "The update feed already has $Version. Raise <Version> in Olympus_2.csproj first."
}

# 1b. Promote: the pilot channel must have this version, and its publish folder must still be here.
if ($Promote) {
    $pilot = Get-FeedIndex $PilotChannel
    if (-not ($pilot -and ($pilot.Assets | Where-Object { $_.Version -eq $Version }))) {
        throw "The pilot channel does not have ${Version}: release it with -Channel pilot first."
    }
    $kept = Join-Path (Split-Path -Parent $PilotPublish) "version.txt"
    if (-not (Test-Path $PilotPublish) -or -not (Test-Path $kept) -or (Get-Content $kept -Raw).Trim() -ne $Version) {
        throw "The pilot build of $Version is not in $PilotPublish any more. Release $Version to everyone without -Promote instead."
    }
}

# 2. The vpk tool, at the pinned version.
$installed = (& dotnet tool list -g | Select-String '^vpk\s+(\S+)').Matches.Groups[1].Value
if ($installed -ne $VpkVersion) {
    Invoke-Checked "Installing vpk" { dotnet tool update -g vpk --version $VpkVersion }
}

# 3. Build (a promote packs the pilot's build again instead).
if (Test-Path $Work) { Remove-Item -Recurse -Force $Work }
if (-not $Promote) {
    Invoke-Checked "dotnet publish" { dotnet publish $Project -c Release -r $Rid --self-contained true -o $Publish -nologo -v q }
    if ($Channel -eq "pilot") { Set-Content -Path (Join-Path $Work "version.txt") -Value $Version }
}

# 4. The previous version from the feed, so vpk can make a delta package (a few MB instead of the full package).
& vpk download http --url $Feed --channel $FeedChannel --outputDir $Releases
if ($LASTEXITCODE -ne 0) { Write-Host "    No previous version downloaded: this version ships as a full package only." }

# 5. Pack: full and delta packages, Olympus-win-Setup.exe, the portable zip and the feed index.
Invoke-Checked "vpk pack" {
    vpk pack --packId Olympus --packVersion $Version --packDir $PackDir --mainExe Olympus_2.exe `
        --packTitle Olympus --packAuthors "Olympus Medical Physics" `
        --icon (Join-Path $Root "Assets\Icons\Olympus Icon.ico") `
        --channel $FeedChannel --runtime $Rid --outputDir $Releases
}

# 5b. The smoke test (B3.14): the packed app (from the portable zip) opens every page on demonstration data in a data folder
#     of its own. A failure stops here: nothing is uploaded.
if ($SmokeTest) {
    $smoke = Join-Path $Work "smoke"
    $packed = Join-Path $Work "packed"
    $portable = Join-Path $Releases "Olympus-$FeedChannel-Portable.zip"
    if (-not (Test-Path $portable)) { throw "No $portable to run the smoke test on." }
    Expand-Archive -Path $portable -DestinationPath $packed -Force
    $exe = Get-ChildItem $packed -Recurse -Filter "Olympus_2.exe" | Select-Object -First 1
    if (-not $exe) { throw "No Olympus_2.exe in $portable." }
    Write-Host "    smoke test: $($exe.FullName)"
    $run = Start-Process -FilePath $exe.FullName -ArgumentList @("--smoke-test", "`"$smoke`"") -PassThru
    if (-not $run.WaitForExit(10 * 60 * 1000)) {
        $run.Kill()
        throw "The smoke test did not finish within 10 minutes: not published. See $smoke."
    }
    $text = Join-Path $smoke "smoke-report.txt"
    if (Test-Path $text) { Get-Content $text | ForEach-Object { Write-Host "    $_" } }
    $json = Join-Path $smoke "smoke-report.json"
    $report = if (Test-Path $json) { Get-Content $json -Raw | ConvertFrom-Json } else { $null }
    if (-not $report -or -not $report.Passed) {
        throw "The smoke test failed: not published. Report and screenshots: $smoke"
    }
    Write-Host "    smoke test passed ($($report.Pages.Count) pages)."
}

if ($DryRun) {
    Write-Host "==> Dry run: packed in $Releases; nothing uploaded."
    return
}

# 6. Upload: this version's packages and the installers first, the index files last, so no computer reads an index
#    that names a file that is not there yet. Older packages already on the feed are not uploaded again.
$indexNames = @("releases.$FeedChannel.json", "assets.$FeedChannel.json", "RELEASES")
$files = Get-ChildItem $Releases -File
$first = $files | Where-Object { $indexNames -notcontains $_.Name -and ($_.Name -like "*$Version*" -or $_.Name -like "Olympus-$FeedChannel-*") }
$last = $files | Where-Object { $indexNames -contains $_.Name }
foreach ($file in @($first) + @($last)) {
    Write-Host "    upload $($file.Name)"
    $cache = if ($indexNames -contains $file.Name -or $file.Name -like "Olympus-$FeedChannel-*") { "no-cache" } else { "public, max-age=31536000, immutable" }
    Invoke-Checked "Uploading $($file.Name)" {
        aws s3 cp $file.FullName "s3://$Bucket/$($file.Name)" --profile $AwsProfile --cache-control $cache --only-show-errors
    }
}

Write-Host "==> Olympus $Version is on the update feed."
Write-Host "    First install on a new computer: $Feed/Olympus-$FeedChannel-Setup.exe"
