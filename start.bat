@echo off
rem ============================================================================
rem  Customer Feedback System - start EVERYTHING in Docker
rem  (SQL Server, Redis, RabbitMQ, Seq, 3 services, gateway and the web app)
rem
rem  Usage:  start.bat            build images if needed and start
rem          start.bat --rebuild  force a rebuild of the images
rem ============================================================================
setlocal EnableExtensions
cd /d "%~dp0"
title Customer Feedback System - Docker

where docker >nul 2>&1
if errorlevel 1 (
  echo  Docker is not installed. Run install-tools.bat first.
  pause
  exit /b 1
)

docker info >nul 2>&1
if errorlevel 1 (
  echo  Docker Desktop is not running.
  echo  Start Docker Desktop, wait until it shows "Engine running", then run start.bat again.
  pause
  exit /b 1
)

if not exist ".env" (
  copy /y ".env.example" ".env" >nul
  echo  Created .env from .env.example - change the passwords before sharing this environment.
)

set "BUILD_FLAG="
if /i "%~1"=="--rebuild" set "BUILD_FLAG=--build"
if not defined BUILD_FLAG (
  docker image inspect customer-feedback-gateway >nul 2>&1
  if errorlevel 1 set "BUILD_FLAG=--build"
)

echo.
echo  Starting containers. The first run builds the images and can take several minutes...
docker compose up -d %BUILD_FLAG%
if errorlevel 1 (
  echo.
  echo  docker compose failed - see the error above.
  pause
  exit /b 1
)

echo.
echo  Waiting for the services to become ready, up to 10 minutes...
powershell -NoProfile -ExecutionPolicy Bypass -Command ^
  "$deadline = (Get-Date).AddMinutes(10);" ^
  "while ((Get-Date) -lt $deadline) {" ^
  "  try { if ((Invoke-WebRequest -UseBasicParsing -Uri 'http://localhost:5100/health/ready' -TimeoutSec 5).StatusCode -eq 200) { exit 0 } } catch { }" ^
  "  Start-Sleep -Seconds 5 }" ^
  "exit 1"
if errorlevel 1 (
  echo  The services are not ready yet. Check the logs with:  docker compose logs -f
  pause
  exit /b 1
)

echo.
echo  ======================================================================
echo   Customer Feedback System is running
echo.
echo   Web app        http://localhost:8080
echo   API gateway    http://localhost:5100
echo   Logs - Seq     http://localhost:5341
echo   RabbitMQ       http://localhost:15672
echo.
echo   Store manager  manager@cfs.local / Manager@12345
echo   Admin          admin@cfs.local / Admin@12345
echo   Customers      register on the sign-up page
echo.
echo   Stop with stop.bat. Follow logs with: docker compose logs -f
echo  ======================================================================
start "" http://localhost:8080
echo.
pause
