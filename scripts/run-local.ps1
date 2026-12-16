# Runs the whole system on this computer: three .NET microservices and the Angular website.
# Needs only .NET 10, Node.js and SQL Server (Express or LocalDB). Started by start.bat.
# Every port, the SQL Server name and the passwords come from .env. Press Ctrl+C to stop everything.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'   # no download progress bars from the health checks
$env:NG_CLI_ANALYTICS = 'false'           # never stop at the Angular usage-data question
Set-Location (Join-Path $PSScriptRoot '..')

# ---- Settings from .env and the SQL Server to use ---------------------------------------------------
. (Join-Path $PSScriptRoot 'local-settings.ps1')
Write-Host "Using SQL Server: $sqlServer ($(if ($sqlUser) { "login $sqlUser" } else { 'Windows login' }))"

# ---- Check the ports are free -------------------------------------------------------------------
foreach ($entry in $ports.GetEnumerator()) {
  $listener = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Loopback, [int]$entry.Value)
  try { $listener.Start(); $listener.Stop() }
  catch { throw "Port $($entry.Value) ($($entry.Key)) is already in use. Close the program using it or change $($entry.Key.ToUpper())_PORT in .env (run stop.bat if an earlier run is still active)." }
}

# ---- Build once ---------------------------------------------------------------------------------
Write-Host 'Building the .NET solution...'
dotnet build CustomerFeedbackSystem.sln --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'Build failed - see the errors above.' }

# ---- Start the three microservices --------------------------------------------------------------
$common = @{
  'ASPNETCORE_ENVIRONMENT' = 'Development'
  'CFS_CONFIG_KEY' = Get-Setting 'CFS_CONFIG_KEY' ''
  'Jwt__SigningKey' = Get-Setting 'JWT_SIGNING_KEY' 'dev-only-signing-key-change-me-0123456789abcdef'
  'Messaging__ConnectionString' = Get-ConnectionString 'CFS_Messaging'
}
$services = @(
  @{ Name = 'Identity.Api'; Dir = 'src/Services/Identity/Identity.Api'; Port = $ports.Identity; Env = @{
      'ConnectionStrings__IdentityDb' = Get-ConnectionString 'CFS_Identity'
      'Encryption__EmailHashKey' = Get-Setting 'EMAIL_HASH_KEY' 'dev-only-email-hash-key-change-me-0123456789'
      'Seed__Users__0__Email' = Get-Setting 'ADMIN_EMAIL' 'admin@cfs.local'
      'Seed__Users__0__Password' = Get-Setting 'ADMIN_PASSWORD' 'Admin@12345'
      'Seed__Users__1__Email' = Get-Setting 'MANAGER_EMAIL' 'manager@cfs.local'
      'Seed__Users__1__Password' = Get-Setting 'MANAGER_PASSWORD' 'Manager@12345' } },
  @{ Name = 'Feedback.Api'; Dir = 'src/Services/Feedback/Feedback.Api'; Port = $ports.Feedback; Env = @{
      'ConnectionStrings__FeedbackDb' = Get-ConnectionString 'CFS_Feedback'
      'Seed__SampleFeedbackCount' = Get-Setting 'SAMPLE_FEEDBACK_COUNT' '200' } },
  @{ Name = 'Analytics.Api'; Dir = 'src/Services/Analytics/Analytics.Api'; Port = $ports.Analytics; Env = @{
      'ConnectionStrings__AnalyticsDb' = Get-ConnectionString 'CFS_Analytics' } }
)

New-Item -ItemType Directory -Force logs | Out-Null
$processes = @()
foreach ($service in $services) {
  # Child processes inherit this environment, so set it right before each start.
  foreach ($entry in @($common.GetEnumerator()) + @($service.Env.GetEnumerator())) { Set-Item -Path "Env:$($entry.Key)" -Value $entry.Value }
  $env:ASPNETCORE_URLS = "http://localhost:$($service.Port)"
  Write-Host "Starting $($service.Name) on port $($service.Port) (log: logs\$($service.Name).log)"
  # Run the built program directly (not 'dotnet run') so stopping it stops the service itself.
  $dll = Join-Path (Resolve-Path $service.Dir) "bin/Debug/net10.0/$($service.Name).dll"
  $processes += Start-Process dotnet -ArgumentList "`"$dll`"" -WorkingDirectory $service.Dir `
    -RedirectStandardOutput "logs/$($service.Name).log" -RedirectStandardError "logs/$($service.Name).err.log" -PassThru -NoNewWindow
}
$processes.Id | Set-Content logs/pids.txt

function Stop-Services {
  foreach ($process in $processes) { Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue }
  Remove-Item logs/pids.txt -ErrorAction SilentlyContinue
}

try {
  # ---- Wait until every service is ready (database created, demo data loaded) -------------------
  Write-Host 'Waiting for the services to be ready (the first start creates the databases and can take a minute)...'
  $deadline = (Get-Date).AddMinutes(4)
  foreach ($service in $services) {
    while ($true) {
      try {
        if ((Invoke-WebRequest -UseBasicParsing -Uri "http://localhost:$($service.Port)/health/ready" -TimeoutSec 5).StatusCode -eq 200) { break }
      } catch { }
      if ((Get-Date) -gt $deadline) { throw "$($service.Name) did not become ready. See logs\$($service.Name).log for the reason." }
      if ($processes | Where-Object { $_.HasExited }) { throw "A service stopped unexpectedly. See the files in the logs folder." }
      Start-Sleep -Seconds 2
    }
    Write-Host "  $($service.Name) is ready"
  }

  Write-Host ''
  Write-Host "  Website      http://localhost:$($ports.Web)   (opens automatically)"
  Write-Host "  APIs         http://localhost:$($ports.Identity)/swagger  http://localhost:$($ports.Feedback)/swagger  http://localhost:$($ports.Analytics)/swagger"
  Write-Host '  Logins       manager@cfs.local / Manager@12345   customer@cfs.local / Customer@12345   admin@cfs.local / Admin@12345'
  Write-Host '  Stop         press Ctrl+C in this window'
  Write-Host ''

  # ---- Start the website (stays in the foreground) ----------------------------------------------
  $env:IDENTITY_PORT = $ports.Identity; $env:FEEDBACK_PORT = $ports.Feedback; $env:ANALYTICS_PORT = $ports.Analytics
  Push-Location client/feedback-ui
  try {
    if (-not (Test-Path node_modules)) { npm ci --no-audit --no-fund }
    npx ng serve --port $ports.Web --open
  }
  finally { Pop-Location }
}
finally {
  Write-Host 'Stopping the services...'
  Stop-Services
  Write-Host 'Stopped.'
}
