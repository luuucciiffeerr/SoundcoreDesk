<#
.SYNOPSIS
    Builds the two distributable zips into the release\ folder and writes SHA256SUMS.txt.
#>
param([string]$Configuration = "Release")

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$project = Join-Path $root "src\SoundcoreDesk.App\SoundcoreDesk.App.csproj"
$release = Join-Path $root "release"
$stage = Join-Path $root "build\stage"

function Publish-And-Zip([string]$Target, [string]$ZipName) {
    if (Test-Path $Target) { Remove-Item $Target -Recurse -Force }
    if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
    New-Item -ItemType Directory -Path $stage -Force | Out-Null

    $selfContainedArg = "-p:SelfContained=false"
    if ($ZipName -like "*selfcontained*") { $selfContainedArg = "-p:SelfContained=true" }

    $publishArgs = @(
        "publish", $project,
        "-c", $Configuration,
        "-r", "win-x64",
        "-o", $Target,
        "-p:PublishSingleFile=true",
        "-p:IncludeNativeLibrariesForSelfExtract=true",
        "-p:DebugType=none",
        $selfContainedArg
    )

    Write-Host "publishing $ZipName ..." -ForegroundColor Cyan
    & dotnet @publishArgs
    if ($LASTEXITCODE -ne 0) { throw "publish failed for $ZipName" }

    Copy-Item (Join-Path $Target "SoundcoreDesk.exe") (Join-Path $stage "SoundcoreDesk.exe") -Force
    foreach ($file in @("install.ps1", "uninstall.ps1", "README.md", "LICENSE")) {
        Copy-Item (Join-Path $root $file) $stage -Force
    }

    $zip = Join-Path $release $ZipName
    if (Test-Path $zip) { Remove-Item $zip -Force }
    Compress-Archive -Path (Join-Path $stage "*") -DestinationPath $zip -Force
    Write-Host "  -> $zip" -ForegroundColor Green
}

New-Item -ItemType Directory -Path $release -Force | Out-Null

Publish-And-Zip (Join-Path $root "build\portable") "SoundcoreDesk-win-x64-portable.zip"
Publish-And-Zip (Join-Path $root "build\selfcontained") "SoundcoreDesk-win-x64-selfcontained.zip"

Get-ChildItem $release -Filter "*.zip" | ForEach-Object {
    $hash = (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower()
    "$hash  $($_.Name)"
} | Set-Content -Path (Join-Path $release "SHA256SUMS.txt") -Encoding ascii

Write-Host ""
Write-Host "Release assets ready:" -ForegroundColor Green
Get-ChildItem $release | ForEach-Object { "  {0,10:N0}  {1}" -f $_.Length, $_.Name }
