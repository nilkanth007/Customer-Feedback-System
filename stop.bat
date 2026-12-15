@echo off
rem ============================================================================
rem  Customer Feedback System - stop the Docker containers
rem
rem  Usage:  stop.bat          stop containers, keep the data
rem          stop.bat --clean  stop containers AND delete all data volumes
rem ============================================================================
setlocal EnableExtensions
cd /d "%~dp0"

if /i "%~1"=="--clean" (
  echo  Stopping containers and deleting the database, queue and log volumes...
  docker compose --profile quality down -v
) else (
  echo  Stopping containers - data is kept. Use "stop.bat --clean" to delete it.
  docker compose --profile quality down
)
echo  Done.
pause
