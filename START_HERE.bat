@echo off
rem Launch the release floating HUD. Elevate automatically so it can read an elevated Hearthstone.
fltmc >nul 2>&1
if errorlevel 1 (
  powershell -NoProfile -ExecutionPolicy Bypass -Command "Start-Process -FilePath '%~dp0bin\Release\net9.0-windows\LuguanWang.exe' -Verb RunAs"
  exit /b
)
start "" "%~dp0bin\Release\net9.0-windows\LuguanWang.exe"
