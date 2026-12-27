@echo off
setlocal
pushd "%~dp0"
chcp 65001 >nul
set "FX=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
set "META=%ProgramFiles(x86)%\Windows Kits\10\UnionMetadata\10.0.26100.0\Windows.winmd"
if not exist "%META%" set "META=%ProgramFiles(x86)%\Windows Kits\10\UnionMetadata\Facade\Windows.WinMD"
if not exist "%META%" goto missing
if not exist "%FX%\csc.exe" goto missing
set "COMMON=/nologo /platform:x64 /codepage:65001 /optimize+ /r:System.Drawing.dll /r:System.Runtime.dll /r:System.Runtime.WindowsRuntime.dll /r:System.Web.Extensions.dll /r:System.Xaml.dll /resource:Main.xaml,DailyView @Drops.rsp"
set "SRC=GameLocation.cs Native.cs Pixels.cs Targets.cs Reader.cs Settlement.cs Rewards.cs Flow.cs LoginFocus.cs Driver.cs Picker.cs App.cs"
if /i "%~1"=="test" goto offline
"%FX%\csc.exe" %COMMON% /r:"%META%" /lib:"%FX%\WPF" /r:WindowsBase.dll /r:PresentationCore.dll /r:PresentationFramework.dll /target:winexe /main:RailApp /win32manifest:app.manifest /win32icon:Daily.ico /out:"..\RailMemo.exe" %SRC%
goto done
:offline
"%FX%\csc.exe" %COMMON% /r:"%META%" /lib:"%FX%\WPF" /r:WindowsBase.dll /r:PresentationCore.dll /r:PresentationFramework.dll /target:exe /main:Offline /out:"tests\Offline.exe" %SRC% tests\Offline.cs
if errorlevel 1 goto done
if "%~2"=="" goto mock
if "%~3"=="" goto samples
"tests\Offline.exe" "%~2" "%~3"
goto done
:samples
"tests\Offline.exe" "%~2"
goto done
:mock
"tests\Offline.exe"
goto done
:missing
echo Windows SDK or .NET Framework is missing.
popd
exit /b 1
:done
set "status=%errorlevel%"
popd
exit /b %status%
