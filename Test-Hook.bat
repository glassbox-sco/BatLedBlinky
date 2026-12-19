@echo off
rem Dry run: shows what would be sent to LEDBlinky, without running it. Edit the paths to match your setup.
set HOOK=%~dp0hook\ledblinky-hook.ps1

echo ---- MAME game ----
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%HOOK%" -EventName game-start -DryRun mame mame "C:\RetroBat\roms\mame\sf2.zip"

echo.
echo ---- Console game ----
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%HOOK%" -EventName game-start -DryRun snes snes9x "C:\RetroBat\roms\snes\Super Mario World (USA).zip"

echo.
echo ---- Game end ----
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%HOOK%" -EventName game-end -DryRun

echo.
pause
