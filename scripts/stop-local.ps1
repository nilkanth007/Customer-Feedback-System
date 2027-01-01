# Stops the services started by start.bat (used by stop.bat when the start window was closed without Ctrl+C).
# With -Reset it also deletes the CFS_ databases named in the services' appsettings.Development.json,
# so the next start creates fresh demo data.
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
# Redis runs in Docker (docker-compose.yml). --reset also removes its container.
if (Get-Command docker -ErrorAction SilentlyContinue) {
  $ErrorActionPreference = 'Continue'
  if ($Reset) { docker compose down *> $null } else { docker compose stop redis *> $null }
  if ($LASTEXITCODE -eq 0) { Write-Host 'Stopped the Redis container.' }
  $ErrorActionPreference = 'Stop'
}

if (-not $Reset) {
  Write-Host 'Your data stays in SQL Server. Use "stop.bat --reset" to delete it and start fresh.'
  return
}
. (Join-Path $PSScriptRoot 'local-settings.ps1')
# Each database is deleted on the server its own service uses (from the appsettings.Development.json files).
foreach ($cs in $allConnectionStrings) {
  $server = Get-SqlServerName $cs
  $database = Get-DatabaseName $cs
  if ($database -notlike 'CFS_*') { Write-Host "  skipped $database on $server (not a CFS_ database)"; continue }
  $connection = New-Object System.Data.SqlClient.SqlConnection (Get-MasterConnectionString $cs)
  try {
    try { $connection.Open() }
    catch { throw "Cannot connect to SQL Server '$server' to delete $database. Check the Server= part of the connection strings in the appsettings.Development.json files.`n$($_.Exception.Message)" }
    $command = $connection.CreateCommand()
    $command.CommandText = "IF DB_ID(@name) IS NOT NULL BEGIN EXEC('ALTER DATABASE ' + @quoted + ' SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE ' + @quoted) END"
    [void]$command.Parameters.AddWithValue('@name', $database)
    [void]$command.Parameters.AddWithValue('@quoted', "[$($database.Replace(']', ']]'))]")
    [void]$command.ExecuteNonQuery()
    Write-Host "  deleted $database on $server"
  }
  finally { $connection.Dispose() }
}
Write-Host 'Done. The next start.bat creates the databases and the demo data again.'
