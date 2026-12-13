@echo off
title KB.Home
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0app\setup.ps1"
echo.
pause
