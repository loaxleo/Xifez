@echo off
rem Xifez - installieren: kopiert sich in den Temp-Ordner und startet das Setup von dort
if exist "%~dp0src\Setup.ps1" goto go
echo.
echo   Bitte die ZIP-Datei zuerst entpacken: Rechtsklick, dann "Alle extrahieren".
echo.
pause
exit /b 1
:go
set "KT=%TEMP%\Xifez-Setup-%RANDOM%%RANDOM%"
xcopy "%~dp0src" "%KT%\src" /e /i /q /y >nul
start "" /d "%TEMP%" powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "%KT%\src\Setup.ps1" -Origin "%~dp0." -Temp "%KT%"
exit
