$ErrorActionPreference = "SilentlyContinue"
$installDir = Join-Path $env:LOCALAPPDATA "Programs\SoundcoreDesk"

$shortcuts = @(
    (Join-Path ([Environment]::GetFolderPath("Desktop")) "SoundcoreDesk.lnk"),
    (Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\SoundcoreDesk.lnk")
)
foreach ($shortcut in $shortcuts) { if (Test-Path $shortcut) { Remove-Item $shortcut -Force } }

Remove-Item "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\SoundcoreDesk" -Recurse -Force
Get-Process -Name SoundcoreDesk -ErrorAction SilentlyContinue | Stop-Process -Force

Start-Sleep -Milliseconds 300
if (Test-Path $installDir) { Remove-Item $installDir -Recurse -Force }

Write-Host "SoundcoreDesk has been uninstalled." -ForegroundColor Green
