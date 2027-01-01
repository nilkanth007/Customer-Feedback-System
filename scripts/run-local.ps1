# Runs the whole system on this computer: Redis (in Docker), three .NET microservices, the API gateway and the
# Angular website. Started by start.bat.
# Nothing is configured here - every setting comes from the projects' own config files:
#   ports              Properties/launchSettings.json of each service and the gateway, and client/feedback-ui/angular.json
#   connection strings appsettings.Development.json of each service (database, message queue, Redis)
#   gateway routes     src/Gateway/ApiGateway/appsettings.Development.json
# Press Ctrl+C to stop everything.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'   # no download progress bars from the health checks
$env:NG_CLI_ANALYTICS = 'false'           # never stop at the Angular usage-data question
Set-Location (Join-Path $PSScriptRoot '..')
. (Join-Path $PSScriptRoot 'local-settings.ps1')

# ---- Check the ports are free -------------------------------------------------------------------
$portOwners = @($services | ForEach-Object { @{ Port = $_.Port; Where = "$($_.Dir)/Properties/launchSettings.json" } }) +
  @{ Port = $webPort; Where = 'client/feedback-ui/angular.json' }
foreach ($owner in $portOwners) {
  $listener = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Loopback, $owner.Port)
  try { $listener.Start(); $listener.Stop() }
  catch { throw "Port $($owner.Port) is already in use. Run stop.bat if an earlier run is still active, or change the port in $($owner.Where)." }
}

# ---- The gateway must send each request to the port its service really uses --------------------
$clusterServices = @{ identity = 'Identity.Api'; feedback = 'Feedback.Api'; analytics = 'Analytics.Api' }
foreach ($cluster in $gateway.Settings.ReverseProxy.Clusters.PSObject.Properties) {
  $target = $services | Where-Object { $_.Name -eq $clusterServices[$cluster.Name] }
  if (-not $target) { continue }
  $address = "$(@($cluster.Value.Destinations.PSObject.Properties)[0].Value.Address)"
  if ($address -notmatch ':(\d+)/?$' -or [int]$Matches[1] -ne $target.Port) {
    throw "The gateway sends $($cluster.Name) requests to '$address' ($($gateway.SettingsFile)), but $($target.Name) runs on port $($target.Port) ($($target.Dir)/Properties/launchSettings.json). Make the two match."
  }
}

# ---- Make sure SQL Server is running and reachable ---------------------------------------------
function Start-LocalSqlServer([string]$server) {
  if (-not $onWindows) { return }
  if ($server -match '^\(localdb\)\\(.+)$') {
    if (Get-Command sqllocaldb -ErrorAction SilentlyContinue) { $ErrorActionPreference = 'Continue'; sqllocaldb start $Matches[1] *> $null }
    return
  }
  $hostPart, $instance = $server.Split('\', 2)
  if ($hostPart -notin @('localhost', '.', '(local)', '127.0.0.1', $env:COMPUTERNAME)) { return }
  $serviceName = if ($instance) { "MSSQL`$$instance" } else { 'MSSQLSERVER' }
  $sqlService = Get-Service -Name $serviceName -ErrorAction SilentlyContinue
  if (-not $sqlService) {
    throw "SQL Server '$server' is not installed on this PC (no Windows service $serviceName). Run install-tools.bat, or change Server= in the appsettings.Development.json files."
  }
  if ($sqlService.Status -ne 'Running') {
    Write-Host "Starting the SQL Server service $serviceName..."
    try { Start-Service $serviceName }
    catch { throw "SQL Server ($serviceName) is stopped. Start it in the Windows 'Services' app, or run start.bat as administrator once." }
  }
}

$checked = @{}
foreach ($service in $services) {
  foreach ($entry in $service.ConnectionStrings.GetEnumerator()) {
    $server = Get-SqlServerName $entry.Value
    if ($checked.ContainsKey($server)) { continue }
    $checked[$server] = $true
    Write-Host "Using SQL Server: $server ($(Get-LoginDescription $entry.Value)) - from $($service.SettingsFile)"
    Start-LocalSqlServer $server
    $connection = New-Object System.Data.SqlClient.SqlConnection ((Get-MasterConnectionString $entry.Value) + ';Connect Timeout=15')
    try { $connection.Open() }
    catch {
      throw "Cannot connect to SQL Server '$server' ($($entry.Key) in $($service.SettingsFile)).`n$($_.Exception.Message)`nCheck the Server= part of the connection strings in the appsettings.Development.json files."
    }
    finally { $connection.Dispose() }
  }
}

# ---- Build once ---------------------------------------------------------------------------------
Write-Host 'Building the .NET solution...'
dotnet build CustomerFeedbackSystem.sln --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'Build failed - see the errors above.' }

New-Item -ItemType Directory -Force logs | Out-Null
$processes = @()

# ---- Start Redis in Docker when the services use one on this PC and it is not running yet ---------
function Test-PortOpen([string]$hostName, [int]$port) {
  $client = New-Object System.Net.Sockets.TcpClient
  try { return $client.ConnectAsync($hostName, $port).Wait(500) -and $client.Connected } catch { return $false } finally { $client.Dispose() }
}
# Docker writes progress to stderr; Windows PowerShell would treat that as an error under 'Stop', so relax it here.
function Invoke-Docker([string[]]$arguments, [switch]$Quiet) {
  $ErrorActionPreference = 'Continue'
  if ($Quiet) { & docker @arguments *> $null } else { & docker @arguments }
  return $LASTEXITCODE -eq 0
}
function Test-DockerReady {
  if (-not (Get-Command docker -ErrorAction SilentlyContinue)) { return $false }
  return (Invoke-Docker @('info') -Quiet)
}
function Start-DockerDesktop {
  if (-not $onWindows) { return $false }
  $exe = Join-Path $env:ProgramFiles 'Docker\Docker\Docker Desktop.exe'
  if (-not (Test-Path $exe)) { return $false }
  Write-Host 'Starting Docker Desktop for Redis (this can take a minute)...'
  Start-Process $exe
  $deadline = (Get-Date).AddMinutes(2)
  while ((Get-Date) -lt $deadline) {
    if (Test-DockerReady) { return $true }
    Start-Sleep -Seconds 3
  }
  return $false
}

$redisStatus = 'off (the services use their in-memory cache)'
$startedRedis = $false
$noRedis = 'not running (the services use their in-memory cache)'
foreach ($redis in $redisEndpoints) {
  $redisStatus = "$($redis.Host):$($redis.Port)"
  if ($redis.Host -notin @('localhost', '127.0.0.1')) { Write-Host "Using Redis at $redisStatus"; continue }
  if (Test-PortOpen $redis.Host $redis.Port) { Write-Host "Redis is already running on port $($redis.Port) - using it"; continue }
  if (-not (Get-Command docker -ErrorAction SilentlyContinue)) {
    Write-Warning 'Docker Desktop is not installed, so Redis cannot start - run install-tools.bat. The services use their in-memory cache for now.'
    $redisStatus = $noRedis; continue
  }
  if (-not (Test-DockerReady) -and -not (Start-DockerDesktop)) {
    Write-Warning 'Docker Desktop is not running, so Redis cannot start - start Docker Desktop and run start.bat again. The services use their in-memory cache for now.'
    $redisStatus = $noRedis; continue
  }
  Write-Host "Starting Redis in Docker on port $($redis.Port) (container cfs-redis; the first time downloads the image)"
  $env:REDIS_PORT = "$($redis.Port)"
  if (Invoke-Docker @('compose', 'up', '-d', 'redis')) { $startedRedis = $true }
  $deadline = (Get-Date).AddSeconds(30)
  while (-not (Test-PortOpen $redis.Host $redis.Port) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 500 }
  if (Test-PortOpen $redis.Host $redis.Port) { $redisStatus = "Redis in Docker on $($redis.Host):$($redis.Port)" }
  else { Write-Warning 'Redis did not start in Docker (see the messages above). The services use their in-memory cache.'; $redisStatus = $noRedis }
}

# ---- Start the three microservices, then the gateway --------------------------------------------
$env:ASPNETCORE_ENVIRONMENT = 'Development'   # each program reads its appsettings.Development.json
foreach ($service in $services) {
  # Running the built program directly does not read launchSettings.json, so pass its address on.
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
  if ($startedRedis) { [void](Invoke-Docker @('compose', 'stop', 'redis') -Quiet) }
  Remove-Item logs/pids.txt -ErrorAction SilentlyContinue
}

# Installs the website packages when they are missing, incomplete or older than package-lock.json.
function Install-WebsitePackages {
  $marker = 'node_modules/.package-lock.json'
  $complete = (Test-Path $marker) -and (Test-Path 'node_modules/@angular/build/package.json') -and
    ((Get-Item $marker -Force).LastWriteTimeUtc -ge (Get-Item 'package-lock.json' -Force).LastWriteTimeUtc)
  if ($complete) { return }
  Write-Host 'Installing the website packages (first start or after an update - this takes a few minutes)...'
  npm ci --no-audit --no-fund
  if ($LASTEXITCODE -ne 0) {
    throw 'Installing the website packages failed - see the npm errors above. A proxy or firewall blocking registry.npmjs.org is a common cause.'
  }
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

  $identity = $services | Where-Object { $_.Name -eq 'Identity.Api' }
  Write-Host ''
  Write-Host "  Website   http://localhost:$webPort   (opens automatically)"
  Write-Host "  Gateway   http://localhost:$($gateway.Port)   (every /api call goes through it; rate limited)"
  Write-Host "  Redis     $redisStatus"
  Write-Host "  APIs      $(($services | Where-Object { $_ -ne $gateway } | ForEach-Object { "http://localhost:$($_.Port)/swagger" }) -join '  ')"
  foreach ($user in @($identity.Settings.Seed.Users)) { Write-Host "  Login     $($user.Email) / $($user.Password)   ($($user.Role))" }
  Write-Host '  Stop      press Ctrl+C in this window'
  Write-Host ''

  # ---- Start the website (stays in the foreground) ----------------------------------------------
  # It reads its own port from angular.json and the gateway's port from the gateway's launchSettings.json.
  Push-Location client/feedback-ui
  try {
    Install-WebsitePackages
    npx ng serve --open
  }
  finally { Pop-Location }
}
finally {
  Write-Host 'Stopping the services...'
  Stop-Services
  Write-Host 'Stopped.'
}
