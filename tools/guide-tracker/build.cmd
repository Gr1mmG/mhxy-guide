@echo off
setlocal
set "HERE=%~dp0"
set "OUT=%HERE%..\..\.local\guide-tracker\bin"
if not exist "%OUT%" mkdir "%OUT%"
set "FRAMEWORK=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FRAMEWORK%\csc.exe" set "FRAMEWORK=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
set "METADATA=%WINDIR%\System32\WinMetadata"
"%FRAMEWORK%\csc.exe" /nologo /target:exe /optimize+ /codepage:65001 /out:"%OUT%\MhxyGuideTracker.exe" ^
    /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:Accessibility.dll ^
    /reference:"%FRAMEWORK%\System.Runtime.dll" /reference:"%METADATA%\Windows.Foundation.winmd" /reference:"%METADATA%\Windows.Storage.winmd" ^
    /reference:"%METADATA%\Windows.Globalization.winmd" /reference:"%METADATA%\Windows.Graphics.winmd" /reference:"%METADATA%\Windows.Media.winmd" ^
    "%HERE%Program.cs" "%HERE%..\shared-monitoring\*.cs" "%HERE%..\shared-ocr\WindowsTextReader.cs"
exit /b %errorlevel%
