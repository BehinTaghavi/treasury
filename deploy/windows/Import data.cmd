@echo off
rem Double-click to replace the test data with the data of a file made by "Export data" (asks first; the data from before is saved).
title Treasury test server
powershell -NoProfile -ExecutionPolicy Bypass -STA -File "%~dp0treasury.ps1" import
echo.
pause
