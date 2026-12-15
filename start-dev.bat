@echo off
rem ============================================================================
rem  Customer Feedback System - development mode
rem  Infrastructure (SQL Server, Redis, RabbitMQ, Seq) runs in Docker; the .NET
rem  services and the Angular dev server run directly on this machine.
rem  Press Ctrl+C in this window to stop the services.
rem ============================================================================
setlocal EnableExtensions
cd /d "%~dp0"
title Customer Feedback System - development

where dotnet >nul 2>&1
if errorlevel 1 goto :missing
where npm >nul 2>&1
if errorlevel 1 goto :missing
where docker >nul 2>&1
if errorlevel 1 goto :missing

docker info >nul 2>&1
if errorlevel 1 (
  echo  Docker Desktop is not running. Start it, wait for "Engine running", then try again.
  pause
  exit /b 1
)

powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\run-local.ps1"
exit /b %errorlevel%

:missing
echo  .NET, Node.js or Docker is missing. Run install-tools.bat first.
pause
exit /b 1
