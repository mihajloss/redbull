@echo off
setlocal
cd /d "%~dp0"
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
for %%F in ("%CSC%") do set "WPF=%%~dpFWPF"
"%CSC%" /nologo /codepage:65001 /optimize+ /target:winexe /out:..\Pokloni.exe /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:"%WPF%\WindowsBase.dll" /r:"%WPF%\UIAutomationClient.dll" /r:"%WPF%\UIAutomationTypes.dll" Vision.cs Strategy.cs Rounds.cs Statistics.cs RunLog.cs Desktop.cs GameTabs.cs Pokloni.cs
if errorlevel 1 exit /b 1
if /I not "%~1"=="test" exit /b 0
"%CSC%" /nologo /codepage:65001 /optimize+ /target:exe /out:Replay.exe /r:System.Drawing.dll Vision.cs Strategy.cs Rounds.cs Statistics.cs RunLog.cs Replay.cs
exit /b %ERRORLEVEL%
