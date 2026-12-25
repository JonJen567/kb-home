# Installs KB.Home for the person signed in. Settings from before are kept. No administrator rights are needed.
# With -Update and a version, KB.Home runs this itself to replace its files, and gets the old ones back if that goes wrong.
# The wizard (setup.iss) runs it with -Quiet: its answers come as parameters, and an error goes to -ErrorFile.
# The other parameters are for testing: other folders, no question, and nothing started or changed in Windows.
param(
    [string]$Target = (Join-Path $env:LOCALAPPDATA 'KB.Home'),
    [string]$Startup = [Environment]::GetFolderPath('Startup'),
    [string]$Programs = [Environment]::GetFolderPath('Programs'),
    [ValidateSet('ask', 'yes', 'no')][string]$Wallpaper = 'ask',
    [string]$Update,
    [switch]$NoStartup,
    [switch]$Quiet,
    [string]$ErrorFile = '',
    [switch]$FilesOnly
)
$ErrorActionPreference = 'Stop'
trap {
    if ($ErrorFile) { Set-Content $ErrorFile $_.Exception.Message -Encoding ASCII }
    Write-Host "`nInstallation stopped: $($_.Exception.Message)" -ForegroundColor Red; exit 1
}
$exe = Join-Path $Target 'KB.Home.exe'
$entry = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\KB.Home'
$files = @(Get-ChildItem $PSScriptRoot -Recurse -File | ForEach-Object { $_.FullName.Substring($PSScriptRoot.Length + 1) })

# All copies: only one can run at a time, wherever it lies. Closing it this way brings the taskbar back.
# Not those of someone else who is signed in on this PC: they are in the way of nothing, and cannot be closed from here.
$session = (Get-Process -Id $PID).SessionId
function Get-Home { @(Get-Process KB.Home -ErrorAction SilentlyContinue | Where-Object { $_.SessionId -eq $session }) }
function Stop-Home {
    $quit = $null
    if ([Threading.EventWaitHandle]::TryOpenExisting('KB.Home.Quit', [ref]$quit)) { [void]$quit.Set(); $quit.Dispose() }
    foreach ($round in 1..40) { if (-not (Get-Home)) { return }; Start-Sleep -Milliseconds 250 }
    foreach ($round in 1..5) { $open = Get-Home; if (-not $open) { return }; $open | Stop-Process -Force -ErrorAction SilentlyContinue; Start-Sleep 1 }   # the second copy would start the first again
    throw 'KB.Home is still running. Close it and try again.'
}
# Whether the desktop is still to be set up: on a new PC, when that went wrong halfway, and after everything was put back. KB.Home
# notes the last two in "backup". An installation from before it did has no such note, and is only set up again if KB.Home never ran
# there: whoever uses it must not get the wallpaper and the icons changed a second time.
function Test-First([string]$Target) {
    $backup = Join-Path $Target 'backup'
    foreach ($note in 'unfinished', 'undone') { if (Test-Path "$backup\$note") { return $true } }
    if (-not (Test-Path "$backup\screens.txt")) { return $true }
    foreach ($own in 'apps.txt', 'guide', 'look.json', 'start.profile') { if (Test-Path "$Target\$own") { return $false } }
    return $true
}
function Copy-App { foreach ($file in $files) { New-Item -ItemType Directory -Force (Split-Path "$Target\$file") | Out-Null; Copy-Item "$PSScriptRoot\$file" "$Target\$file" -Force } }
function Set-About {
    [IO.File]::WriteAllLines("$Target\files.txt", [string[]]($files + 'files.txt'))   # what uninstall.ps1 takes away
    if ($FilesOnly) { return }
    New-Item $entry -Force | Out-Null
    $about = @{ DisplayName = 'KB.Home'; DisplayVersion = (Get-Item $exe).VersionInfo.ProductVersion; Publisher = 'KB.Home'; DisplayIcon = $exe; InstallLocation = $Target
        UninstallString = "`"$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe`" -NoProfile -ExecutionPolicy Bypass -File `"$Target\uninstall.ps1`"" }
    foreach ($name in $about.Keys) { Set-ItemProperty $entry $name $about[$name] }
    foreach ($name in 'NoModify', 'NoRepair') { Set-ItemProperty $entry $name 1 -Type DWord }
}

if ($Update) {
    $work = Join-Path $Target 'update'
    $old = Join-Path $work 'old'
    $had = @()
    $ready = $false   # every old file has a copy
    try {
        Set-Location $Target
        Stop-Home
        foreach ($file in $files) {
            if (-not (Test-Path "$Target\$file")) { continue }
            New-Item -ItemType Directory -Force (Split-Path "$old\$file") | Out-Null
            Copy-Item "$Target\$file" "$old\$file"
            $had += $file
        }
        $ready = $true
        Copy-App
        $now = (Get-Item $exe).VersionInfo.ProductVersion
        if ($now -ne $Update) { throw "The download held version $now instead of $Update." }
        $home1 = Start-Process $exe -PassThru
        if ($home1.WaitForExit(10000)) { throw 'The new version did not start.' }
        Set-About
        Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
    } catch {
        $why = $_.Exception.Message
        try { Stop-Home } catch { }
        if ($ready) {   # before that nothing was replaced, and what is there is all there is
            foreach ($file in $files) { if ($had -notcontains $file) { Remove-Item "$Target\$file" -ErrorAction SilentlyContinue } }
            foreach ($file in $had) { Copy-Item "$old\$file" "$Target\$file" -Force -ErrorAction SilentlyContinue }
        }
        try { Set-Content "$work\error.txt" $why -Encoding UTF8 } catch { }   # a full disk must not keep it from starting again
        Start-Process $exe
    }
    return
}

if (-not [Environment]::Is64BitOperatingSystem) { throw 'This needs 64-bit Windows.' }
if ([Environment]::OSVersion.Version.Build -lt 22000) { throw 'This needs Windows 11.' }
$first = Test-First $Target
if ($first -and $Wallpaper -eq 'ask') {
    Write-Host 'KB.Home takes the place of your desktop icons and taskbar. Removing it puts everything back.'
    $Wallpaper = if ((Read-Host 'Use its dark wallpaper too? (Y/N)') -match '^\s*[yj]') { 'yes' } else { 'no' }
}

if (-not $FilesOnly) { Stop-Home }
Write-Host 'Copying files...'
New-Item -ItemType Directory -Force $Target | Out-Null
Copy-App
foreach ($file in $files) { Unblock-File "$Target\$file" }   # Windows marks files from the internet, and would ask about each program
Set-About
$shell = New-Object -ComObject WScript.Shell
if ($NoStartup) { Remove-Item "$Startup\KB.Home.lnk" -ErrorAction SilentlyContinue }
foreach ($place in @($Programs) + @($Startup | Where-Object { -not $NoStartup })) {
    $link = $shell.CreateShortcut("$place\KB.Home.lnk")
    $link.TargetPath = $exe; $link.WorkingDirectory = $Target; $link.Description = 'KB.Home'
    $link.Save()
}
if ($FilesOnly) { Write-Host "Files are in $Target"; return }

Write-Host 'Starting...'
if ($first) {
    $apply = Start-Process $exe $(if ($Wallpaper -eq 'yes') { '--apply' } else { '--apply keep' }) -Wait -PassThru   # keeps a copy of the old wallpaper first
    if ($apply.ExitCode -ne 0) { throw "The home screen could not be set up. See $Target\error.log" }
}
if ($Quiet) { return }   # the wizard offers to open it
Start-Process $exe
Write-Host "`nDone. KB.Home starts by itself with Windows. Ctrl+Alt+M opens its control menu." -ForegroundColor Green
Write-Host 'Remove it under Settings > Apps.'
