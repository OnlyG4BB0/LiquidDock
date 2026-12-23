@echo off
rem Toglie LiquidDock dall'avvio e rimette la barra di Windows com'era.
start "" /wait "%~dp0LiquidDock.exe" --disinstalla
