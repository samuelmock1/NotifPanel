@echo off
rem Builds NotifPanel into the "dist" folder. Close NotifPanel first (tray icon, Exit).
cd /d "%~dp0"
dotnet publish src\NotifPanel -c Release -o dist --nologo
if errorlevel 1 (echo. & echo The build failed. If it says a file is in use, close NotifPanel and try again.) else (echo. & echo Done. Start it with dist\NotifPanel.exe)
