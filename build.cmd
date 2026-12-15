@echo off
rem build.cmd [output]        builds KB.Home with the compiler that is part of Windows
rem build.cmd test output     builds and runs the tests
setlocal
cd /d "%~dp0"
set FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
set WM=%WINDIR%\System32\WinMetadata
set KIND=/target:winexe /main:Program
set FILES=src\*.cs
set OUT=%~1
if "%OUT%"=="" set OUT=KB.Home.exe
if "%OUT%"=="test" (
  set KIND=/target:exe /main:Tests
  set FILES=src\*.cs tests\*.cs
  set OUT=%~2
)
"%FW%\csc.exe" /nologo %KIND% /win32icon:icon.ico /resource:update-url.txt /resource:update-key.public /resource:sounds\drops-move.wav /resource:sounds\drops-open.wav /resource:sounds\drops-back.wav /resource:sounds\drops-bell.wav /resource:sounds\clicks-move.wav /resource:sounds\clicks-open.wav /resource:sounds\clicks-back.wav /resource:sounds\clicks-bell.wav /resource:sounds\round-move.wav /resource:sounds\round-open.wav /resource:sounds\round-back.wav /resource:sounds\round-bell.wav /resource:sounds\switches-move.wav /resource:sounds\switches-open.wav /resource:sounds\switches-back.wav /resource:sounds\switches-bell.wav /resource:sounds\tones-move.wav /resource:sounds\tones-open.wav /resource:sounds\tones-back.wav /resource:sounds\tones-bell.wav /resource:sounds\knocks-move.wav /resource:sounds\knocks-open.wav /resource:sounds\knocks-back.wav /resource:sounds\knocks-bell.wav /nowarn:618 /platform:x64 /optimize /out:"%OUT%" /lib:"%FW%\WPF" /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:System.Xaml.dll /r:UIAutomationClient.dll /r:UIAutomationTypes.dll /r:UIAutomationProvider.dll /r:Microsoft.CSharp.dll /r:System.Core.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:"%FW%\System.Runtime.dll" /r:"%FW%\System.Threading.Tasks.dll" /r:"%FW%\System.Runtime.WindowsRuntime.dll" /r:"%WM%\Windows.Foundation.winmd" /r:"%WM%\Windows.Media.winmd" /r:"%WM%\Windows.Storage.winmd" /r:"%WM%\Windows.UI.winmd" /r:"%WM%\Windows.ApplicationModel.winmd" /r:"%WM%\Windows.Devices.winmd" %FILES% || exit /b 1
if "%~1"=="test" "%OUT%"
