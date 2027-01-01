@echo off
rem ============================================================================
rem  Customer Feedback System - install prerequisites and project dependencies
rem
rem  Installs (with winget, only what is missing):
rem    Git, .NET 10 SDK, Node.js LTS, SQL Server Express   (k6 optional)
rem  Then restores the .NET tools and packages and the Angular npm packages.
rem  Docker Desktop is only used to run Redis (the cache).
rem
rem  Usage:  double-click, or run  install-tools.bat  from a terminal.
rem ============================================================================
setlocal EnableExtensions
cd /d "%~dp0"
title Customer Feedback System - install tools

echo.
echo  Customer Feedback System - tool installer
echo  ==========================================
echo.

where winget >nul 2>&1
if errorlevel 1 goto :no_winget

set "FAILED=0"
set "INSTALLED=0"

echo  Checking prerequisites...
call :ensure_tool git Git.Git "Git"
call :ensure_dotnet
call :ensure_node
call :ensure_sqlserver
call :ensure_docker

echo.
choice /c YN /n /m "  Also install k6 for load testing? [Y/N] "
if errorlevel 2 goto :after_k6
call :ensure_tool k6 GrafanaLabs.k6 "k6"
:after_k6

rem Make freshly installed tools usable in this window without reopening it.
set "PATH=%PATH%;%ProgramFiles%\Git\cmd;%ProgramFiles%\dotnet;%ProgramFiles%\nodejs;%ProgramFiles%\Docker\Docker\resources\bin;%ProgramFiles%\k6"

if "%FAILED%"=="1" goto :install_failed

echo.
echo  Setting up the project...

where dotnet >nul 2>&1
if errorlevel 1 goto :reopen
echo   [..] Restoring .NET tools and packages
dotnet tool restore
if errorlevel 1 goto :setup_failed
dotnet restore CustomerFeedbackSystem.sln
if errorlevel 1 goto :setup_failed

where npm >nul 2>&1
if errorlevel 1 goto :reopen
echo   [..] Installing Angular packages - this can take a few minutes
pushd client\feedback-ui
call npm ci --no-audit --no-fund
if errorlevel 1 (
  popd
  goto :setup_failed
)
popd

echo.
echo  ==========================================
echo   Setup complete. Next steps:
echo     start.bat       - start the system and open http://localhost:18080
echo     run-tests.bat   - run all tests
echo     stop.bat        - stop the services if start.bat was closed without Ctrl+C
echo     queue-status.bat - show what is waiting in the message queue
echo     Redis runs in Docker: keep Docker Desktop installed; start.bat starts it.
echo     Database connection: appsettings.Development.json of each service.
echo     Ports: Properties\launchSettings.json of each service.
echo  ==========================================
echo.
pause
exit /b 0

rem ---------------------------------------------------------------------------
rem  :ensure_tool <command> <winget-id> <display-name>
rem ---------------------------------------------------------------------------
:ensure_tool
where %1 >nul 2>&1
if not errorlevel 1 (
  echo   [ok] %~3 is installed
  exit /b 0
)
echo   [..] Installing %~3
winget install --id %2 --exact --silent --accept-package-agreements --accept-source-agreements
if errorlevel 1 (
  echo   [!!] Could not install %~3 automatically. Please install it manually.
  set "FAILED=1"
  exit /b 1
)
set "INSTALLED=1"
exit /b 0

rem ---------------------------------------------------------------------------
rem  :ensure_sqlserver - any local SQL Server works: Express, Developer or LocalDB
rem ---------------------------------------------------------------------------
:ensure_sqlserver
sc query "MSSQL$SQLEXPRESS" >nul 2>&1
if not errorlevel 1 (
  echo   [ok] SQL Server Express is installed
  exit /b 0
)
sc query "MSSQLSERVER" >nul 2>&1
if not errorlevel 1 (
  echo   [ok] SQL Server is installed
  exit /b 0
)
where sqllocaldb >nul 2>&1
if not errorlevel 1 (
  echo   [ok] SQL Server LocalDB is installed
  exit /b 0
)
echo   [..] Installing SQL Server 2022 Express - free; Windows asks for administrator permission
winget install --id Microsoft.SQLServer.2022.Express --exact --silent --accept-package-agreements --accept-source-agreements
if errorlevel 1 (
  echo   [!!] Could not install SQL Server Express automatically.
  echo        Download "Express" from https://www.microsoft.com/sql-server/sql-server-downloads
  echo        and choose the "Basic" installation.
  set "FAILED=1"
  exit /b 1
)
set "INSTALLED=1"
exit /b 0

rem ---------------------------------------------------------------------------
rem  :ensure_docker - Docker Desktop runs Redis. Not fatal: without it the
rem  services use an in-memory cache.
rem ---------------------------------------------------------------------------
:ensure_docker
where docker >nul 2>&1
if not errorlevel 1 (
  echo   [ok] Docker Desktop is installed ^(runs Redis^)
  exit /b 0
)
echo   [..] Installing Docker Desktop ^(runs Redis; Windows asks for permission^)
winget install --id Docker.DockerDesktop --exact --silent --accept-package-agreements --accept-source-agreements
if errorlevel 1 (
  echo   [!!] Could not install Docker Desktop. The system still works, with an
  echo        in-memory cache instead of Redis. Get it from https://www.docker.com/products/docker-desktop
  exit /b 0
)
echo   [ok] Docker Desktop installed. Start it once from the Start menu; it may ask to
echo        update WSL or restart Windows.
set "INSTALLED=1"
exit /b 0

rem ---------------------------------------------------------------------------
rem  :ensure_dotnet - the solution needs the .NET 10 SDK
rem ---------------------------------------------------------------------------
:ensure_dotnet
dotnet --list-sdks 2>nul | findstr /r /c:"^10\." >nul
if not errorlevel 1 (
  echo   [ok] .NET 10 SDK is installed
  exit /b 0
)
echo   [..] Installing .NET 10 SDK
winget install --id Microsoft.DotNet.SDK.10 --exact --silent --accept-package-agreements --accept-source-agreements
if errorlevel 1 (
  echo   [!!] Could not install the .NET 10 SDK. Download it from https://dotnet.microsoft.com/download
  set "FAILED=1"
  exit /b 1
)
set "INSTALLED=1"
exit /b 0

rem ---------------------------------------------------------------------------
rem  :ensure_node - the Angular 22 client needs Node.js 22.22+ or 24+
rem ---------------------------------------------------------------------------
:ensure_node
set "NODE_MAJOR=0"
set "NODE_MINOR=0"
for /f "tokens=1,2 delims=." %%v in ('node -v 2^>nul') do (
  set "NODE_MAJOR=%%v"
  set "NODE_MINOR=%%w"
)
set "NODE_MAJOR=%NODE_MAJOR:v=%"
if %NODE_MAJOR% GEQ 24 goto :node_ok
if %NODE_MAJOR% EQU 22 if %NODE_MINOR% GEQ 22 goto :node_ok
if %NODE_MAJOR% GTR 0 (
  echo   [..] Node.js %NODE_MAJOR%.%NODE_MINOR% is too old - upgrading to the current LTS
  winget upgrade --id OpenJS.NodeJS.LTS --exact --silent --accept-package-agreements --accept-source-agreements
) else (
  echo   [..] Installing Node.js LTS
  winget install --id OpenJS.NodeJS.LTS --exact --silent --accept-package-agreements --accept-source-agreements
)
if errorlevel 1 (
  echo   [!!] Could not install Node.js. Download the LTS version from https://nodejs.org
  set "FAILED=1"
  exit /b 1
)
set "INSTALLED=1"
exit /b 0

:node_ok
echo   [ok] Node.js %NODE_MAJOR%.%NODE_MINOR% is installed
exit /b 0

rem ---------------------------------------------------------------------------
:no_winget
echo  winget, the Windows package manager, was not found.
echo  Install "App Installer" from the Microsoft Store, then run this script again,
echo  or install these manually: Git, .NET 10 SDK, Node.js LTS, SQL Server Express.
echo.
pause
exit /b 1

:install_failed
echo.
echo  Some tools could not be installed - see the messages above.
echo  Install them manually, then run install-tools.bat again.
echo.
pause
exit /b 1

:reopen
echo.
echo  New tools were installed but are not visible in this window yet.
echo  Close this window, open a new one and run install-tools.bat again.
echo.
pause
exit /b 1

:setup_failed
echo.
echo  Project setup failed - see the error above. Fix it and run install-tools.bat again.
echo.
pause
exit /b 1
