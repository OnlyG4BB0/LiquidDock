@echo off
rem Installa LiquidDock per questo utente: parte da solo all'accesso. Non servono permessi di amministratore.
rem Se il programma non c'e' ancora (sorgenti appena scaricati) lo compila con gli strumenti gia' presenti in Windows.
if not exist "%~dp0LiquidDock.exe" powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Compila.ps1"
if not exist "%~dp0LiquidDock.exe" (echo Compilazione non riuscita. & pause & exit /b 1)
start "" /wait "%~dp0LiquidDock.exe" --installa
