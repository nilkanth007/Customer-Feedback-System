@echo off
rem ============================================================================
rem  Customer Feedback System - start EVERYTHING in Docker
rem  (SQL Server, Redis, RabbitMQ, Seq, 3 services, gateway and the web app)
rem  Ports are read from .env - change them there if one is already in use.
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

rem Ports come from .env (defaults below match .env.example).
set "WEB_PORT=18080"
set "GATEWAY_PORT=18100"
set "SEQ_PORT=18341"
set "RABBITMQ_UI_PORT=18673"
for /f "usebackq eol=# tokens=1,* delims==" %%a in (".env") do (
  if /i "%%a"=="WEB_PORT" set "WEB_PORT=%%b"
  if /i "%%a"=="GATEWAY_PORT" set "GATEWAY_PORT=%%b"
  if /i "%%a"=="SEQ_PORT" set "SEQ_PORT=%%b"
  if /i "%%a"=="RABBITMQ_UI_PORT" set "RABBITMQ_UI_PORT=%%b"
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
  "  try { if ((Invoke-WebRequest -UseBasicParsing -Uri 'http://localhost:%GATEWAY_PORT%/health/ready' -TimeoutSec 5).StatusCode -eq 200) { exit 0 } } catch { }" ^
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
echo   Web app        http://localhost:%WEB_PORT%
echo   API gateway    http://localhost:%GATEWAY_PORT%
echo   Logs - Seq     http://localhost:%SEQ_PORT%
echo   RabbitMQ       http://localhost:%RABBITMQ_UI_PORT%   user/password from .env
echo.
echo   Store manager  manager@cfs.local / Manager@12345
echo   Admin          admin@cfs.local / Admin@12345
echo   Customers      register on the sign-up page
echo.
echo   Stop with stop.bat. Follow logs with: docker compose logs -f
echo  ======================================================================
start "" http://localhost:%WEB_PORT%
echo.
pause
