# Uploads the marketing website to its S3 bucket. Run it after every change to the page:
#   powershell -NoProfile -ExecutionPolicy Bypass -File website/deploy.ps1
# The bucket's set-up and the DNS records: deploy/aws.md, "Website".
param(
    [string]$Bucket = "olympusmedicalphysics.com",
    [string]$Region = "us-east-2",
    [string]$AwsProfile = "olympus"
)
$ErrorActionPreference = "Stop"

# Only these files and the pictures in img/ are public. Add a line for each new file of the site.
$files = @(
    @{ Name = "favicon.svg"; Type = "image/svg+xml"; Cache = "max-age=86400" }
    @{ Name = "index.html"; Type = "text/html; charset=utf-8"; Cache = "max-age=300" }
)

# The pictures go first, the page last, so the page never names a picture that is not there yet.
$types = @{ ".webp" = "image/webp"; ".png" = "image/png" }
$pictures = Get-ChildItem (Join-Path $PSScriptRoot "img") -File | Where-Object { $types[$_.Extension] } |
    ForEach-Object { @{ Name = "img/$($_.Name)"; Type = $types[$_.Extension]; Cache = "max-age=3600" } }
$files = @($pictures) + $files

foreach ($file in $files) {
    $path = Join-Path $PSScriptRoot $file.Name
    if (-not (Test-Path $path)) { throw "$($file.Name) is missing from $PSScriptRoot." }
    if ($file.Type -like "text/*" -and (Select-String -Path $path -Pattern "__[A-Z_]+__" -CaseSensitive -Quiet)) { throw "$($file.Name) still has a placeholder." }
}
foreach ($file in $files) {
    Write-Host "    upload $($file.Name)"
    aws s3 cp (Join-Path $PSScriptRoot $file.Name) "s3://$Bucket/$($file.Name)" --region $Region --profile $AwsProfile `
        --content-type $file.Type --cache-control $file.Cache --only-show-errors
    if ($LASTEXITCODE -ne 0) { throw "Uploading $($file.Name) failed (exit code $LASTEXITCODE)." }
}
Write-Host "==> The website is uploaded: http://$Bucket.s3-website.$Region.amazonaws.com"
