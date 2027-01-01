@echo off
rem ============================================================================
rem  Customer Feedback System - start everything on this computer
rem    Redis (in Docker), 3 microservices (Identity, Feedback, Analytics),
rem    the API gateway and the website
rem  Needs: .NET 10 SDK, Node.js, SQL Server and Docker Desktop for Redis
rem  (run install-tools.bat once). Without Docker it still runs, with an
rem  in-memory cache instead of Redis.
rem  Ports and database connections come from each microservice's own config:
rem    Properties\launchSettings.json and appsettings.Development.json.
rem  Stop: press Ctrl+C in this window (or run stop.bat).
rem ============================================================================
setlocal EnableExtensions
cd /d "%~dp0"
title Customer Feedback System

where dotnet >nul 2>&1
if errorlevel 1 goto :missing_tools
where npm >nul 2>&1
if errorlevel 1 goto :missing_tools

powershell -NoProfile -ExecutionPolicy Bypass -File "scripts\run-local.ps1"
if errorlevel 1 (
  echo.
  echo  The system stopped with an error - see the message above.
  echo  Service logs are in the "logs" folder.
  pause
  exit /b 1
)
exit /b 0

:missing_tools
echo  .NET or Node.js is not installed. Run install-tools.bat first.
pause
exit /b 1
