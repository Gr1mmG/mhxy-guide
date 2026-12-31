@echo off
setlocal
set "HERE=%~dp0"
set "ROOT=%HERE%..\..\.."
set "OUT=%ROOT%\.local\quiz\bin"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%OUT%" mkdir "%OUT%"
"%CSC%" /nologo /target:winexe /optimize+ /codepage:65001 /out:"%OUT%\MhxyQuiz.exe" /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:Accessibility.dll /resource:"%ROOT%\question-bank\keju.sqlite3",MhxyQuiz.Bank "%HERE%Program.cs" "%HERE%QuizBank.cs" "%HERE%QuizForm.cs"
exit /b %errorlevel%
