# Stops the services started by start.bat (used by stop.bat when the start window was closed without Ctrl+C).
# With -Reset it also deletes the four CFS_ databases, so the next start creates fresh demo data.
param([switch]$Reset)
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
$stopped = 0
if (Test-Path logs/pids.txt) {
  foreach ($id in Get-Content logs/pids.txt) {
    if (Get-Process -Id $id -ErrorAction SilentlyContinue) { Stop-Process -Id $id -Force; $stopped++ }
  }
  Remove-Item logs/pids.txt
}
# The website (Angular dev server) runs as a node process.
if ($env:OS -eq 'Windows_NT') {
  Get-CimInstance Win32_Process -Filter "Name = 'node.exe'" |
    Where-Object { $_.CommandLine -like '*feedback-ui*' -and $_.CommandLine -like '*serve*' } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force; $stopped++ }
}
Write-Host "Stopped $stopped process(es)."

if (-not $Reset) {
  Write-Host 'Your data stays in SQL Server. Use "stop.bat --reset" to delete it and start fresh.'
  return
}
. (Join-Path $PSScriptRoot 'local-settings.ps1')
Write-Host "Deleting the CFS databases on $sqlServer..."
$connection = New-Object System.Data.SqlClient.SqlConnection (Get-ConnectionString 'master')
$connection.Open()
try {
  foreach ($database in 'CFS_Identity', 'CFS_Feedback', 'CFS_Analytics', 'CFS_Messaging') {
    $command = $connection.CreateCommand()
    $command.CommandText = "IF DB_ID('$database') IS NOT NULL BEGIN ALTER DATABASE [$database] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$database]; END"
    [void]$command.ExecuteNonQuery()
    Write-Host "  deleted $database"
  }
}
finally { $connection.Dispose() }
Write-Host 'Done. The next start.bat creates the databases and the demo data again.'
