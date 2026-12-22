@echo off
rem Runs 1-may-cu-sao-luu.ps1 as administrator.
net session >nul 2>&1 || (powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -ArgumentList ' %*' -Verb RunAs" & exit /b)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0cai-dat\1-may-cu-sao-luu.ps1" %*
pause
