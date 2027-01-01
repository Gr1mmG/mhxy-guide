@echo off
setlocal
set "HERE=%~dp0"
set "ROOT=%HERE%..\..\.."
set "SHARED=%HERE%..\..\shared-monitoring"
set "OUT=%ROOT%\.local\timer\bin"
if not exist "%OUT%" mkdir "%OUT%"
set "EXE=MhxyTimer.exe"
if not "%~1"=="" set "EXE=%~1"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
"%CSC%" /nologo /target:winexe /optimize+ /codepage:65001 /out:"%OUT%\%EXE%" /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:Accessibility.dll /reference:System.Web.Extensions.dll ^
    /resource:"%HERE%..\templates\652x543.png",MhxyTimer.Template.652x543 /resource:"%HERE%..\templates\812x663.png",MhxyTimer.Template.812x663 /resource:"%HERE%..\templates\1036x831.png",MhxyTimer.Template.1036x831 ^
    "%HERE%Program.cs" "%HERE%TimerCore.cs" "%HERE%TimerForm.cs" "%HERE%TreasureBoxMonitor.cs" "%HERE%TreasureBoxMatcher.cs" "%HERE%MonitoringTests.cs" "%SHARED%\*.cs" "%HERE%..\..\shared-ui\MonitorPresentation.cs"
exit /b %errorlevel%
