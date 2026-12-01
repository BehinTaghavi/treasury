@echo off
rem Double-click to save all test data in one file (for example to send it to the reviewer; never through GitHub).
title Treasury test server
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0treasury.ps1" export
echo.
pause
