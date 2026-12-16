# Makes the website's pictures (website/img) again from the app itself, on demonstration data only (made-up sites):
#   powershell -NoProfile -ExecutionPolicy Bypass -File website/make-images.ps1
# Needs ffmpeg. Look at every picture before you upload it with deploy.ps1.
$ErrorActionPreference = "Stop"
$shots = Join-Path ([IO.Path]::GetTempPath()) "olympus-website-shots"
$img = Join-Path $PSScriptRoot "img"
New-Item -ItemType Directory -Force $shots, $img | Out-Null

$env:OLYMPUS_WEBSITE_SHOTS = $shots
try { dotnet test (Join-Path $PSScriptRoot "..\Tests\Olympus_2.Tests\Olympus_2.Tests.csproj") -nologo --filter "FullyQualifiedName~WebsiteScreenshotTests" }
finally { Remove-Item Env:OLYMPUS_WEBSITE_SHOTS }
if ($LASTEXITCODE -ne 0) { throw "Taking the pictures failed (exit code $LASTEXITCODE)." }

function Convert-Shot([string]$Source, [string]$Name, [string]$Filter, [switch]$Fallback) {
    $from = Join-Path $shots "$Source.png"
    ffmpeg -v error -y -i $from -vf $Filter -c:v libwebp -quality 88 -compression_level 6 (Join-Path $img "$Name.webp")
    if ($LASTEXITCODE -ne 0) { throw "ffmpeg failed on $Name.webp." }
    if (-not $Fallback) { return }
    $palette = "[0]$Filter,scale=1440:-2:flags=lanczos,split[a][b];[a]palettegen=max_colors=256:stats_mode=full[p];[b][p]paletteuse=dither=sierra2_4a"
    ffmpeg -v error -y -i $from -filter_complex $palette (Join-Path $img "$Name.png")
    if ($LASTEXITCODE -ne 0) { throw "ffmpeg failed on $Name.png." }
}

# Computers: the whole window, with a .png for browsers without WebP. Phones: a crop that stays readable.
Convert-Shot "site-workspace" "site-workspace" "null" -Fallback
Convert-Shot "unit-performance" "unit-performance" "null" -Fallback
Convert-Shot "test-readings" "test-readings" "scale=2400:-2:flags=lanczos" -Fallback
Convert-Shot "site-workspace" "site-workspace-phone" "crop=690:1060:808:122"
Convert-Shot "unit-performance-narrow" "unit-performance-phone" "crop=1632:2036:1616:250,scale=1080:-2:flags=lanczos"
Convert-Shot "test-readings" "test-readings-phone" "crop=810:1216:2770:340,scale=760:-2:flags=lanczos"
Get-ChildItem $img | Select-Object Name, Length
