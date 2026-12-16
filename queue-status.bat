@echo off
rem ============================================================================
rem  Customer Feedback System - show what is waiting in the message queue
rem  (database CFS_Messaging). Normally 0: messages are removed once the
rem  Analytics service has handled them. Useful for the resilience demo.
rem ============================================================================
setlocal EnableExtensions
cd /d "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -File "scripts\queue-status.ps1"
pause
