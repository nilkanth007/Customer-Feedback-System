@echo off
rem ============================================================================
rem  Customer Feedback System - stop the services if start.bat was closed
rem  without Ctrl+C.
rem
rem  Usage:  stop.bat          stop; your data stays in SQL Server
rem          stop.bat --reset  stop AND delete the four CFS_ databases, so the
rem                            next start.bat begins with fresh demo data
rem ============================================================================
setlocal EnableExtensions
cd /d "%~dp0"
set "RESET="
if /i "%~1"=="--reset" set "RESET=-Reset"
powershell -NoProfile -ExecutionPolicy Bypass -File "scripts\stop-local.ps1" %RESET%
pause
