param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64",
    [switch]$SelfContained
)

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$out = Join-Path $root "dist"

if (Test-Path $out) { Remove-Item $out -Recurse -Force }

$dotnetArgs = @(
    "publish", (Join-Path $root "src\SoundcoreDesk.App\SoundcoreDesk.App.csproj"),
    "-c", $Configuration,
    "-r", $Runtime,
    "-o", $out,
    "-p:PublishSingleFile=true",
    "-p:IncludeNativeLibrariesForSelfExtract=true",
    "-p:DebugType=none"
)

if ($SelfContained) {
    $dotnetArgs += "-p:SelfContained=true"
} else {
    $dotnetArgs += "-p:SelfContained=false"
}

Write-Host ("dotnet " + ($dotnetArgs -join " ")) -ForegroundColor DarkGray
& dotnet @dotnetArgs

Write-Host ""
Write-Host "Done. Executable: $out\SoundcoreDesk.exe" -ForegroundColor Green
