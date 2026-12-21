# Shared by run-local.ps1 and stop-local.ps1: reads .env and works out the SQL Server connection.
# Dot-source it from the project folder:  . (Join-Path $PSScriptRoot 'local-settings.ps1')
if (-not (Test-Path .env)) { Copy-Item .env.example .env }
$onWindows = $env:OS -eq 'Windows_NT'

# ---- Settings from .env -------------------------------------------------------------------------
$cfg = @{}
foreach ($line in Get-Content .env) {
  if ($line -match '^\s*([A-Za-z_][A-Za-z0-9_]*)\s*=(.*)$') { $cfg[$Matches[1]] = $Matches[2].Trim() }
}
function Get-Setting([string]$name, [string]$default) {
  if ($cfg.ContainsKey($name) -and $cfg[$name] -ne '') { return $cfg[$name] }
  return $default
}
$ports = @{
  Web = Get-Setting 'WEB_PORT' '18080'
  Identity = Get-Setting 'IDENTITY_PORT' '18101'; Feedback = Get-Setting 'FEEDBACK_PORT' '18102'; Analytics = Get-Setting 'ANALYTICS_PORT' '18103'
}

# ---- Find SQL Server ----------------------------------------------------------------------------
function Find-SqlServer {
  $configured = Get-Setting 'SQL_SERVER' ''
  if ($configured) { return $configured }
  if ($onWindows) {
    foreach ($candidate in @(@{ Service = 'MSSQL$SQLEXPRESS'; Server = 'localhost\SQLEXPRESS' }, @{ Service = 'MSSQLSERVER'; Server = 'localhost' })) {
      $service = Get-Service -Name $candidate.Service -ErrorAction SilentlyContinue
      if ($service) {
        if ($service.Status -ne 'Running') {
          Write-Host "Starting the SQL Server service $($candidate.Service)..."
          try { Start-Service $candidate.Service } catch { throw "SQL Server ($($candidate.Service)) is stopped. Start it from the Windows 'Services' app, or run start.bat as administrator." }
        }
        return $candidate.Server
      }
    }
    if (Get-Command sqllocaldb -ErrorAction SilentlyContinue) {
      sqllocaldb start MSSQLLocalDB | Out-Null
      return '(localdb)\MSSQLLocalDB'
    }
  }
  throw 'No SQL Server found. Run install-tools.bat, or set SQL_SERVER in the .env file.'
}
$sqlServer = Find-SqlServer
$sqlUser = Get-Setting 'SQL_USER' ''
$sqlAuth = if ($sqlUser) { "User Id=$sqlUser;Password=$(Get-Setting 'SQL_PASSWORD' '')" } else { 'Trusted_Connection=True' }
function Get-ConnectionString([string]$database) {
  return "Server=$sqlServer;Database=$database;$sqlAuth;TrustServerCertificate=True;Encrypt=True;Max Pool Size=8"
}

