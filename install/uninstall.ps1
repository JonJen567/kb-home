# Removes KB.Home and its settings, and puts the old desktop back. Anything else that lies in its folder stays.
param([string]$Target = $PSScriptRoot, [string]$Startup = [Environment]::GetFolderPath('Startup'), [string]$Programs = [Environment]::GetFolderPath('Programs'), [switch]$FilesOnly)
$ErrorActionPreference = 'Stop'
trap { Write-Host "`nNot removed: $($_.Exception.Message)" -ForegroundColor Red; if (-not $FilesOnly) { Read-Host 'Press Enter to close' | Out-Null }; exit 1 }
$exe = Join-Path $Target 'KB.Home.exe'
$back = $true   # the desktop is as it was before KB.Home
# Takes away what belongs to KB.Home. When the desktop could not be put back, the copies of the old wallpaper stay, as they may be
# the only ones, and so does the file that says what went wrong.
function Remove-Own([string]$Target, [bool]$back) {
    $mine = 'guide', 'start.profile', 'screens', 'apps.txt', 'games.txt', 'game-marks.txt', 'play-time.txt', 'look.json', 'lights.json', 'ps5', 'sounds-on', 'side-panel-off', 'side-panel-2-off', 'side-panel-3-off', 'side-panel-4-off', 'side-panel-5-off', 'notifications-off', 'windows-start-menu', 'windows-taskbar', 'errors.log', 'crashes.log', 'taskbar', 'look.json.bad', 'look.json.new', 'lights.json.new', 'ps5.new', 'apps.txt.new', 'games.txt.new', 'game-marks.txt.new', 'play-time.txt.new', 'icons-back'
    $folders = 'looks', 'icons', 'update'
    if ($back) { $mine += 'error.log'; $folders += 'backup' }
    foreach ($file in [IO.File]::ReadAllLines("$Target\files.txt") + $mine) { Remove-Item -LiteralPath "$Target\$file" -Force -ErrorAction SilentlyContinue }
    if ((Test-Path "$Target\fonts") -and -not (Get-ChildItem -LiteralPath "$Target\fonts" -Force)) { Remove-Item -LiteralPath "$Target\fonts" }   # fonts that someone put there stay
    foreach ($folder in $folders) { Remove-Item -LiteralPath "$Target\$folder" -Recurse -Force -ErrorAction SilentlyContinue }
    if (-not (Get-ChildItem -LiteralPath $Target -Force)) { Remove-Item -LiteralPath $Target }
}
if (-not ((Test-Path "$Target\files.txt") -and (Test-Path $exe))) { throw "$Target is not a KB.Home folder" }

if (-not $FilesOnly) {
    if ((Read-Host 'Remove KB.Home and its settings? (Y/N)') -notmatch '^\s*[yj]') { return }
    # Closes the home screen, and brings the icons, the taskbar and the old wallpaper back.
    $undo = Start-Process $exe '--undo' -Wait -PassThru
    $back = $undo.ExitCode -eq 0
    $session = (Get-Process -Id $PID).SessionId   # someone else who is signed in keeps theirs
    foreach ($round in 1..40) { if (-not (Get-Process KB.Home -ErrorAction SilentlyContinue | Where-Object { $_.SessionId -eq $session })) { break }; Start-Sleep -Milliseconds 250 }
    foreach ($round in 1, 2) { Get-Process KB.Home -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | Stop-Process -Force; Start-Sleep 1 }
    Remove-Item 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\KB.Home' -ErrorAction SilentlyContinue
    Start-Sleep 4   # Windows goes on reading the old wallpaper from here until it has made its own copy
}
foreach ($link in "$Startup\KB.Home.lnk", "$Programs\KB.Home.lnk") { if (Test-Path $link) { Remove-Item $link } }
Set-Location $env:TEMP
Remove-Own $Target $back
if (-not $FilesOnly -and $back) { Write-Host 'KB.Home is removed.'; Start-Sleep 3 }
if (-not $back) {
    Write-Host "KB.Home is removed, but not everything on your desktop could be put back." -ForegroundColor Yellow
    if (Test-Path "$Target\backup") { Write-Host "Your old wallpaper is in $Target\backup" }
    if (Test-Path "$Target\error.log") { Write-Host "What went wrong is in $Target\error.log" }
    Read-Host 'Press Enter to close' | Out-Null
}
