# Puts a new Olympus version on the update feed (D340, docs/updater-plan.md). Windows, win-x64, channel "win".
#
#   .\Packaging\release.ps1            # build, pack and upload <Version> from Olympus_2.csproj
#   .\Packaging\release.ps1 -DryRun    # build and pack only; nothing is uploaded
#
# Needs: the .NET SDK, the AWS CLI signed in as the "olympus" profile (aws sso login --profile olympus), and the
# vpk tool (installed below if missing). Every installed Olympus finds the new version within 4 hours, or at its
# next start, downloads it and installs it when it exits.
param(
    [switch]$DryRun,
    [string]$AwsProfile = "olympus"
)
$ErrorActionPreference = "Stop"

$VpkVersion = "1.2.161"   # keep equal to the Velopack package in Directory.Packages.props
$Feed = "https://olympus-updates-369523796343.s3.us-east-2.amazonaws.com"   # = AppUpdates.FeedUrl
$Bucket = "olympus-updates-369523796343"
$Channel = "win"
$Rid = "win-x64"

$Root = Split-Path -Parent $PSScriptRoot
$Project = Join-Path $Root "Olympus_2.csproj"
$Work = Join-Path $Root "artifacts\release-$Channel"
$Publish = Join-Path $Work "publish"
$Releases = Join-Path $Work "releases"

function Invoke-Checked([string]$What, [scriptblock]$Command) {
    & $Command
    if ($LASTEXITCODE -ne 0) { throw "$What failed (exit code $LASTEXITCODE)" }
}

$Version = ([xml](Get-Content $Project)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not $Version) { throw "No <Version> in Olympus_2.csproj" }
Write-Host "==> Olympus $Version for $Rid (channel $Channel)"

if (Get-Process | Where-Object { $_.ProcessName -like 'Olympus_2*' -and $_.Path -like "$Root*" }) {
    throw "Olympus from this checkout is running; close it first (it locks the build output)."
}

# 1. Stop when the feed already has this version: Velopack never installs the same version twice.
$index = $null
try { $index = Invoke-RestMethod "$Feed/releases.$Channel.json" }
catch { Write-Host "    No releases.$Channel.json on the feed yet: this is the first version." }
if ($index -and ($index.Assets | Where-Object { $_.Version -eq $Version })) {
    throw "The update feed already has $Version. Raise <Version> in Olympus_2.csproj first."
}

# 2. The vpk tool, at the pinned version.
$installed = (& dotnet tool list -g | Select-String '^vpk\s+(\S+)').Matches.Groups[1].Value
if ($installed -ne $VpkVersion) {
    Invoke-Checked "Installing vpk" { dotnet tool update -g vpk --version $VpkVersion }
}

# 3. Build.
if (Test-Path $Work) { Remove-Item -Recurse -Force $Work }
Invoke-Checked "dotnet publish" { dotnet publish $Project -c Release -r $Rid --self-contained true -o $Publish -nologo -v q }

# 4. The previous version from the feed, so vpk can make a delta package (a few MB instead of the full package).
& vpk download http --url $Feed --channel $Channel --outputDir $Releases
if ($LASTEXITCODE -ne 0) { Write-Host "    No previous version downloaded: this version ships as a full package only." }

# 5. Pack: full and delta packages, Olympus-win-Setup.exe, the portable zip and the feed index.
Invoke-Checked "vpk pack" {
    vpk pack --packId Olympus --packVersion $Version --packDir $Publish --mainExe Olympus_2.exe `
        --packTitle Olympus --packAuthors "Olympus Medical Physics" `
        --icon (Join-Path $Root "Assets\Icons\Olympus Icon.ico") `
        --channel $Channel --runtime $Rid --outputDir $Releases
}

if ($DryRun) {
    Write-Host "==> Dry run: packed in $Releases; nothing uploaded."
    return
}

# 6. Upload: this version's packages and the installers first, the index files last, so no computer reads an index
#    that names a file that is not there yet. Older packages already on the feed are not uploaded again.
$indexNames = @("releases.$Channel.json", "assets.$Channel.json", "RELEASES")
$files = Get-ChildItem $Releases -File
$first = $files | Where-Object { $indexNames -notcontains $_.Name -and ($_.Name -like "*$Version*" -or $_.Name -like "Olympus-$Channel-*") }
$last = $files | Where-Object { $indexNames -contains $_.Name }
foreach ($file in @($first) + @($last)) {
    Write-Host "    upload $($file.Name)"
    $cache = if ($indexNames -contains $file.Name -or $file.Name -like "Olympus-$Channel-*") { "no-cache" } else { "public, max-age=31536000, immutable" }
    Invoke-Checked "Uploading $($file.Name)" {
        aws s3 cp $file.FullName "s3://$Bucket/$($file.Name)" --profile $AwsProfile --cache-control $cache --only-show-errors
    }
}

Write-Host "==> Olympus $Version is on the update feed."
Write-Host "    First install on a new computer: $Feed/Olympus-$Channel-Setup.exe"
