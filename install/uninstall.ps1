# Removes KB.Home and its settings, and puts the old desktop back. Anything else that lies in its folder stays.
param([string]$Target = $PSScriptRoot, [string]$Startup = [Environment]::GetFolderPath('Startup'), [string]$Programs = [Environment]::GetFolderPath('Programs'), [switch]$FilesOnly)
$ErrorActionPreference = 'Stop'
trap { Write-Host "`nNot removed: $($_.Exception.Message)" -ForegroundColor Red; if (-not $FilesOnly) { Read-Host 'Press Enter to close' | Out-Null }; exit 1 }
$exe = Join-Path $Target 'KB.Home.exe'
if (-not ((Test-Path "$Target\files.txt") -and (Test-Path $exe))) { throw "$Target is not a KB.Home folder" }

if (-not $FilesOnly) {
    if ((Read-Host 'Remove KB.Home and its settings? (Y/N)') -notmatch '^\s*[yj]') { return }
    # Closes the home screen, and brings the icons, the taskbar and the old wallpaper back.
    if (Test-Path "$Target\backup\screens.txt") { Start-Process $exe '--undo' -Wait }
    foreach ($round in 1..40) { if (-not (Get-Process KB.Home -ErrorAction SilentlyContinue)) { break }; Start-Sleep -Milliseconds 250 }
    foreach ($round in 1, 2) { Get-Process KB.Home -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | Stop-Process -Force; Start-Sleep 1 }
    Remove-Item 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\KB.Home' -ErrorAction SilentlyContinue
    Start-Sleep 4   # Windows goes on reading the old wallpaper from here until it has made its own copy
}
foreach ($link in "$Startup\KB.Home.lnk", "$Programs\KB.Home.lnk") { if (Test-Path $link) { Remove-Item $link } }
Set-Location $env:TEMP
$mine = 'guide', 'start.profile', 'screens', 'apps.txt', 'games.txt', 'game-marks.txt', 'look.json', 'lights.json', 'ps5', 'sounds-on', 'side-panel-off', 'side-panel-2-off', 'side-panel-3-off', 'side-panel-4-off', 'side-panel-5-off', 'notifications-off', 'windows-start-menu', 'windows-taskbar', 'error.log', 'errors.log', 'crashes.log', 'taskbar', 'look.json.bad', 'look.json.new', 'lights.json.new'
foreach ($file in [IO.File]::ReadAllLines("$Target\files.txt") + $mine) { Remove-Item -LiteralPath "$Target\$file" -Force -ErrorAction SilentlyContinue }
if ((Test-Path "$Target\fonts") -and -not (Get-ChildItem -LiteralPath "$Target\fonts" -Force)) { Remove-Item -LiteralPath "$Target\fonts" }   # fonts that someone put there stay
foreach ($folder in 'looks', 'icons', 'update', 'backup') { Remove-Item -LiteralPath "$Target\$folder" -Recurse -Force -ErrorAction SilentlyContinue }
if (-not (Get-ChildItem -LiteralPath $Target -Force)) { Remove-Item -LiteralPath $Target }
if (-not $FilesOnly) { Write-Host 'KB.Home is removed.'; Start-Sleep 3 }
