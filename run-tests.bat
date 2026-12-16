@echo off
rem ============================================================================
rem  Customer Feedback System - run all automated tests
rem    .NET unit + integration tests with a coverage report (coverage\index.html)
rem    Angular unit tests with coverage
rem  The message-queue tests need a real SQL Server. They use SQL Server Express
rem  or LocalDB when one is found, or the connection string in CFS_TEST_SQLSERVER;
rem  otherwise they are skipped.
rem ============================================================================
setlocal EnableExtensions
cd /d "%~dp0"
title Customer Feedback System - tests
set "RESULT=0"

if not defined CFS_TEST_SQLSERVER (
  sc query "MSSQL$SQLEXPRESS" >nul 2>&1 && set "CFS_TEST_SQLSERVER=Server=localhost\SQLEXPRESS;Trusted_Connection=True;TrustServerCertificate=True"
)
if not defined CFS_TEST_SQLSERVER (
  sc query "MSSQLSERVER" >nul 2>&1 && set "CFS_TEST_SQLSERVER=Server=localhost;Trusted_Connection=True;TrustServerCertificate=True"
)
if not defined CFS_TEST_SQLSERVER (
  where sqllocaldb >nul 2>&1 && set "CFS_TEST_SQLSERVER=Server=(localdb)\MSSQLLocalDB;Trusted_Connection=True;TrustServerCertificate=True"
)
if defined CFS_TEST_SQLSERVER echo  Message-queue tests use: %CFS_TEST_SQLSERVER%
if not defined CFS_TEST_SQLSERVER echo  No SQL Server found - the message-queue tests are skipped.

echo.
echo  [1/2] .NET tests with coverage
if exist TestResults rmdir /s /q TestResults
dotnet tool restore >nul
dotnet test CustomerFeedbackSystem.sln --settings coverage.runsettings --results-directory TestResults
if errorlevel 1 set "RESULT=1"
dotnet reportgenerator -reports:"TestResults/**/coverage.cobertura.xml" -targetdir:coverage -reporttypes:"TextSummary;Html" >nul
if exist coverage\Summary.txt type coverage\Summary.txt | findstr /c:"Line coverage" /c:"Branch coverage"

echo.
echo  [2/2] Angular tests
pushd client\feedback-ui
if not exist node_modules call npm ci --no-audit --no-fund
call npm run test:ci
if errorlevel 1 set "RESULT=1"
popd

echo.
if "%RESULT%"=="0" (
  echo  All tests passed. Backend coverage report: coverage\index.html
) else (
  echo  Some tests FAILED - see the output above.
)
pause
exit /b %RESULT%
