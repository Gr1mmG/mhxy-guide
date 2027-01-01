@echo off
setlocal
set "HERE=%~dp0"
set "ROOT=%HERE%..\..\.."
set "OUT=%ROOT%\.local\quiz\bin"
if not exist "%OUT%" mkdir "%OUT%"
set "FRAMEWORK=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FRAMEWORK%\csc.exe" set "FRAMEWORK=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
set "METADATA=%WINDIR%\System32\WinMetadata"
set "SHARED=%HERE%..\..\shared-monitoring"
"%FRAMEWORK%\csc.exe" /nologo /target:winexe /optimize+ /codepage:65001 /out:"%OUT%\MhxyQuiz.exe" ^
    /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:Accessibility.dll ^
    /reference:"%FRAMEWORK%\System.Runtime.dll" /reference:"%METADATA%\Windows.Foundation.winmd" /reference:"%METADATA%\Windows.Storage.winmd" ^
    /reference:"%METADATA%\Windows.Globalization.winmd" /reference:"%METADATA%\Windows.Graphics.winmd" /reference:"%METADATA%\Windows.Media.winmd" ^
    /resource:"%ROOT%\question-bank\keju.sqlite3",MhxyQuiz.Bank "%HERE%*.cs" "%SHARED%\*.cs" "%HERE%..\..\shared-ocr\WindowsTextReader.cs" "%HERE%..\..\shared-ui\MonitorPresentation.cs"
exit /b %errorlevel%
