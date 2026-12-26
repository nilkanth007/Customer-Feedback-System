# Runs the whole system on this computer: Redis (Garnet), three .NET microservices, the API gateway and the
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
    if (Get-Command sqllocaldb -ErrorAction SilentlyContinue) { sqllocaldb start $Matches[1] 2>$null | Out-Null }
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

# ---- Start Redis (Garnet) when the services use one on this PC and it is not running yet ----------
function Test-PortOpen([string]$hostName, [int]$port) {
  $client = New-Object System.Net.Sockets.TcpClient
  try { return $client.ConnectAsync($hostName, $port).Wait(500) -and $client.Connected } catch { return $false } finally { $client.Dispose() }
}
# Garnet is a local .NET tool (dotnet-tools.json). Its program is run directly, so stopping it really stops it.
function Find-GarnetServer {
  $version = (Read-JsonFile 'dotnet-tools.json').tools.'garnet-server'.version
  $packages = ((dotnet nuget locals global-packages --list) -replace '^global-packages:\s*', '').Trim()
  if (-not $packages) { $packages = Join-Path $HOME '.nuget/packages' }
  $folder = Join-Path $packages "garnet-server/$version"
  if (-not (Test-Path $folder)) { dotnet tool restore | Out-Null }   # downloads it the first time
  if (-not (Test-Path $folder)) { return $null }
  return (Get-ChildItem $folder -Recurse -Filter GarnetServer.dll | Select-Object -First 1).FullName
}
$redisStatus = 'off (the services use their in-memory cache)'
foreach ($redis in $redisEndpoints) {
  $redisStatus = "$($redis.Host):$($redis.Port)"
  if ($redis.Host -notin @('localhost', '127.0.0.1')) { Write-Host "Using Redis at $redisStatus"; continue }
  if (Test-PortOpen $redis.Host $redis.Port) { Write-Host "Redis is already running on port $($redis.Port) - using it"; continue }
  $garnetDll = Find-GarnetServer
  if (-not $garnetDll) {
    Write-Warning "Garnet (Redis) is not installed - run install-tools.bat. The services use their in-memory cache for now."
    $redisStatus = 'not running (the services use their in-memory cache)'
    continue
  }
  Write-Host "Starting Redis (Garnet) on port $($redis.Port) (log: logs\Garnet.log)"
  $processes += Start-Process dotnet -ArgumentList "`"$garnetDll`" --port $($redis.Port) --bind 127.0.0.1 --memory 256m --index 16m" `
    -RedirectStandardOutput 'logs/Garnet.log' -RedirectStandardError 'logs/Garnet.err.log' -PassThru -NoNewWindow
  $deadline = (Get-Date).AddSeconds(20)
  while (-not (Test-PortOpen $redis.Host $redis.Port) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 500 }
  if (-not (Test-PortOpen $redis.Host $redis.Port)) {
    Write-Warning "Garnet did not start (see logs\Garnet.err.log). The services use their in-memory cache."
    $redisStatus = 'not running (the services use their in-memory cache)'
  }
  else { $redisStatus = "Garnet on $($redis.Host):$($redis.Port)" }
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
