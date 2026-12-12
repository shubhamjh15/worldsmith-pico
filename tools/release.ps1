# Publishes the judges' APK as a GitHub release. Run from the repo root on the laptop after the APK is built:
#   powershell -ExecutionPolicy Bypass -File tools/release.ps1 -Apk unity/Builds/Worldsmith.apk -Version v1.0.0
# Needs the GitHub CLI (gh) signed in to the repo owner's account.
# The hackathon rules say the submitted release must not change until winners are announced, so this refuses to
# overwrite an existing release.
param(
    [Parameter(Mandatory = $true)][string]$Apk,
    [Parameter(Mandatory = $true)][string]$Version
)
$ErrorActionPreference = "Stop"

if (-not (Test-Path $Apk)) { throw "APK not found: $Apk" }
if ($Version -notmatch '^v\d+\.\d+\.\d+$') { throw "Version should look like v1.0.0" }
if ((Get-Item $Apk).Length -lt 1MB) { throw "That APK is smaller than 1 MB; check the build." }

gh release view $Version 2>$null
if ($LASTEXITCODE -eq 0) { throw "Release $Version already exists. Use a new version instead of changing it." }

$dirty = git status --porcelain
if ($dirty) { throw "Commit or stash your changes first, so the release matches the code on GitHub." }

$sha = git rev-parse --short HEAD
$hash = (Get-FileHash $Apk -Algorithm SHA256).Hash.ToLower()
$notes = Get-Content docs/RELEASE_NOTES.md -Raw
$notes = $notes.Replace("{{VERSION}}", $Version).Replace("{{COMMIT}}", $sha).Replace("{{SHA256}}", $hash)
$notesFile = New-TemporaryFile
Set-Content -Path $notesFile -Value $notes -Encoding utf8

Copy-Item $Apk -Destination "Worldsmith.apk" -Force
git tag -a $Version -m "Worldsmith $Version"
git push origin $Version
gh release create $Version "Worldsmith.apk" --title "Worldsmith $Version" --notes-file $notesFile
Remove-Item "Worldsmith.apk", $notesFile
Write-Host "Released $Version from $sha. APK sha256 $hash"
