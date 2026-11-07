# Builds self-contained Olympus packages from Windows.
#
#   .\Packaging\publish.ps1                          # win-x64
#   .\Packaging\publish.ps1 win-x64 win-arm64 linux-x64 osx-arm64
#
# Linux/macOS builds produced on Windows are plain folders; see CROSS_PLATFORM.md for
# turning the macOS output into an .app bundle (or run publish.sh on the Mac instead).
param([string[]]$Rids = @("win-x64"))
$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent $PSScriptRoot
$Project = Join-Path $Root "Olympus_2.csproj"
$Out = Join-Path $Root "artifacts"

foreach ($Rid in $Rids) {
    Write-Host "==> Publishing $Rid"
    $Dest = Join-Path $Out "$Rid\publish"
    if (Test-Path (Join-Path $Out $Rid)) { Remove-Item -Recurse -Force (Join-Path $Out $Rid) }
    dotnet publish $Project -c Release -r $Rid --self-contained true -o $Dest
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed for $Rid" }

    if ($Rid -like "win-*") {
        Compress-Archive -Path (Join-Path $Dest "*") -DestinationPath (Join-Path $Out "olympus-$Rid.zip") -Force
        Write-Host "    -> $Out\olympus-$Rid.zip"
    } else {
        Write-Host "    -> $Dest"
    }
}
