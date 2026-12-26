@echo off
chcp 65001 >nul
title Antigravity Gemini-chan Neon Live - Uninstaller
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0uninstall.ps1"
echo.
pause
