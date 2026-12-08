<#
.SYNOPSIS
    Installs SoundcoreDesk for the current user and creates desktop / start menu shortcuts.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\install.ps1

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\install.ps1 -NoDesktopShortcut
#>
param(
    [switch]$NoDesktopShortcut,
    [switch]$NoStartMenuShortcut
)

$ErrorActionPreference = "Stop"

$exeName = "SoundcoreDesk.exe"
$installDir = Join-Path $env:LOCALAPPDATA "Programs\SoundcoreDesk"
$scriptDir = $PSScriptRoot

# Prefer a packaged build next to this script, then any build output in the repo.
$candidates = @(
    (Join-Path $scriptDir $exeName),
    (Join-Path $scriptDir "dist\$exeName")
)
$source = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1

if (-not $source) {
    $found = Get-ChildItem -Path $scriptDir -Recurse -Filter $exeName -ErrorAction SilentlyContinue |
        Select-Object -First 1
    if ($found) { $source = $found.FullName }
}

if (-not $source) {
    Write-Host "Could not find $exeName next to this script." -ForegroundColor Red
    Write-Host "Build it first:  dotnet publish src\SoundcoreDesk.App -c Release -r win-x64 -o dist -p:PublishSingleFile=true" -ForegroundColor Yellow
    exit 1
}

if (Test-Path $installDir) { Remove-Item $installDir -Recurse -Force }
New-Item -ItemType Directory -Path $installDir -Force | Out-Null
Copy-Item $source -Destination (Join-Path $installDir $exeName) -Force
Copy-Item (Join-Path $scriptDir "uninstall.ps1") -Destination $installDir -Force -ErrorAction SilentlyContinue

$installed = Join-Path $installDir $exeName
$wsh = New-Object -ComObject WScript.Shell

function New-Shortcut([string]$path, [string]$description) {
    $lnk = $wsh.CreateShortcut($path)
    $lnk.TargetPath = $installed
    $lnk.WorkingDirectory = $installDir
    $lnk.IconLocation = "$installed,0"
    $lnk.Description = $description
    $lnk.Save()
}

$description = "Windows client for Anker Soundcore earbuds"

if (-not $NoDesktopShortcut) {
    $desktop = [Environment]::GetFolderPath("Desktop")
    New-Shortcut (Join-Path $desktop "SoundcoreDesk.lnk") $description
    Write-Host "Desktop shortcut created" -ForegroundColor Green
}

if (-not $NoStartMenuShortcut) {
    $programs = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs"
    New-Shortcut (Join-Path $programs "SoundcoreDesk.lnk") $description
    Write-Host "Start menu shortcut created" -ForegroundColor Green
}

# Register an uninstall entry so it shows up in Settings > Installed apps.
$uninstallKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\SoundcoreDesk"
New-Item -Path $uninstallKey -Force | Out-Null
Set-ItemProperty -Path $uninstallKey -Name "DisplayName" -Value "SoundcoreDesk"
Set-ItemProperty -Path $uninstallKey -Name "DisplayVersion" -Value "1.0.0"
Set-ItemProperty -Path $uninstallKey -Name "Publisher" -Value "SoundcoreDesk"
Set-ItemProperty -Path $uninstallKey -Name "InstallLocation" -Value $installDir
Set-ItemProperty -Path $uninstallKey -Name "DisplayIcon" -Value $installed
$uninstallCmd = 'powershell.exe -ExecutionPolicy Bypass -File "' + (Join-Path $installDir 'uninstall.ps1') + '"'
Set-ItemProperty -Path $uninstallKey -Name "UninstallString" -Value $uninstallCmd
Set-ItemProperty -Path $uninstallKey -Name "NoModify" -Value 1 -Type DWord
Set-ItemProperty -Path $uninstallKey -Name "EstimatedSize" -Value 30000 -Type DWord

Write-Host ""
Write-Host "SoundcoreDesk installed to $installDir" -ForegroundColor Green
Write-Host "Start it from the desktop shortcut, or launch SoundcoreDesk.exe directly." -ForegroundColor Gray
