# Development mode on Windows: infrastructure in Docker, .NET services and the Angular dev server as local processes.
# Usually started through start-dev.bat. Every port and password comes from .env. Press Ctrl+C to stop.
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
if (-not (Test-Path .env)) { Copy-Item .env.example .env }

# Load .env (KEY=value lines; # starts a comment line).
$cfg = @{}
foreach ($line in Get-Content .env) {
  if ($line -match '^\s*([A-Za-z_][A-Za-z0-9_]*)\s*=(.*)$') { $cfg[$Matches[1]] = $Matches[2].Trim() }
}
function Get-Setting([string]$name, [string]$default) {
  if ($cfg.ContainsKey($name) -and $cfg[$name] -ne '') { return $cfg[$name] }
  return $default
}
$ports = @{
  Web = Get-Setting 'DEV_WEB_PORT' '18200'; Gateway = Get-Setting 'GATEWAY_PORT' '18100'
  Identity = Get-Setting 'IDENTITY_PORT' '18101'; Feedback = Get-Setting 'FEEDBACK_PORT' '18102'; Analytics = Get-Setting 'ANALYTICS_PORT' '18103'
  Sql = Get-Setting 'SQL_PORT' '18433'; Redis = Get-Setting 'REDIS_PORT' '18379'; Rabbit = Get-Setting 'RABBITMQ_PORT' '18672'; Seq = Get-Setting 'SEQ_PORT' '18341'
}
$sqlPassword = Get-Setting 'SQL_SA_PASSWORD' 'Dev_Passw0rd!2026'

Write-Host 'Starting SQL Server, Redis, RabbitMQ and Seq in Docker...'
docker compose up -d sqlserver redis rabbitmq seq
if ($LASTEXITCODE -ne 0) { throw 'docker compose failed.' }

Write-Host 'Waiting for SQL Server and RabbitMQ to become healthy...'
do {
  Start-Sleep -Seconds 3
  $sql = docker inspect -f '{{.State.Health.Status}}' (docker compose ps -q sqlserver)
  $mq = docker inspect -f '{{.State.Health.Status}}' (docker compose ps -q rabbitmq)
} until ($sql -eq 'healthy' -and $mq -eq 'healthy')

# Build once up front: four parallel 'dotnet run' builds would fight over the shared project outputs.
Write-Host 'Building the .NET solution...'
dotnet build CustomerFeedbackSystem.sln --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'Build failed - see the errors above.' }

# Settings shared by all services (environment variables override appsettings.Development.json).
$common = @{
  'ASPNETCORE_ENVIRONMENT' = 'Development'
  'CFS_CONFIG_KEY' = Get-Setting 'CFS_CONFIG_KEY' ''
  'Jwt__SigningKey' = Get-Setting 'JWT_SIGNING_KEY' 'dev-only-signing-key-change-me-0123456789abcdef'
  'Redis__ConnectionString' = "localhost:$($ports.Redis),abortConnect=false"
  'RabbitMq__Port' = $ports.Rabbit
  'RabbitMq__UserName' = Get-Setting 'RABBITMQ_USER' 'cfs'
  'RabbitMq__Password' = Get-Setting 'RABBITMQ_PASSWORD' 'Dev_Rabbit!2026'
  'Serilog__WriteTo__2__Args__serverUrl' = "http://localhost:$($ports.Seq)"
}
function Get-ConnectionString([string]$database) {
  return "Server=localhost,$($ports.Sql);Database=$database;User Id=sa;Password=$sqlPassword;TrustServerCertificate=True;Encrypt=True"
}
$services = @(
  @{ Name = 'Identity.Api'; Project = 'src/Services/Identity/Identity.Api'; Port = $ports.Identity; Env = @{
      'ConnectionStrings__IdentityDb' = Get-ConnectionString 'CFS_Identity'
      'Encryption__EmailHashKey' = Get-Setting 'EMAIL_HASH_KEY' 'dev-only-email-hash-key-change-me-0123456789'
      'Seed__Users__0__Email' = Get-Setting 'ADMIN_EMAIL' 'admin@cfs.local'
      'Seed__Users__0__Password' = Get-Setting 'ADMIN_PASSWORD' 'Admin@12345'
      'Seed__Users__1__Email' = Get-Setting 'MANAGER_EMAIL' 'manager@cfs.local'
      'Seed__Users__1__Password' = Get-Setting 'MANAGER_PASSWORD' 'Manager@12345' } },
  @{ Name = 'Feedback.Api'; Project = 'src/Services/Feedback/Feedback.Api'; Port = $ports.Feedback; Env = @{
      'ConnectionStrings__FeedbackDb' = Get-ConnectionString 'CFS_Feedback'
      'Seed__SampleFeedbackCount' = Get-Setting 'SAMPLE_FEEDBACK_COUNT' '200' } },
  @{ Name = 'Analytics.Api'; Project = 'src/Services/Analytics/Analytics.Api'; Port = $ports.Analytics; Env = @{
      'ConnectionStrings__AnalyticsDb' = Get-ConnectionString 'CFS_Analytics' } },
  @{ Name = 'ApiGateway'; Project = 'src/Gateway/ApiGateway'; Port = $ports.Gateway; Env = @{
      'ReverseProxy__Clusters__identity__Destinations__d1__Address' = "http://localhost:$($ports.Identity)/"
      'ReverseProxy__Clusters__feedback__Destinations__d1__Address' = "http://localhost:$($ports.Feedback)/"
      'ReverseProxy__Clusters__analytics__Destinations__d1__Address' = "http://localhost:$($ports.Analytics)/"
      'Cors__AllowedOrigins__0' = "http://localhost:$($ports.Web)" } }
)

New-Item -ItemType Directory -Force logs | Out-Null
$processes = @()
foreach ($service in $services) {
  # Child processes inherit the current environment, so set it right before each start.
  foreach ($entry in @($common.GetEnumerator()) + @($service.Env.GetEnumerator())) { Set-Item -Path "Env:$($entry.Key)" -Value $entry.Value }
  $env:ASPNETCORE_URLS = "http://localhost:$($service.Port)"
  Write-Host "Starting $($service.Name) on port $($service.Port) (log: logs\$($service.Name).log)"
  $processes += Start-Process dotnet -ArgumentList "run --no-build --no-launch-profile --project $($service.Project)" `
    -RedirectStandardOutput "logs/$($service.Name).log" -RedirectStandardError "logs/$($service.Name).err.log" -PassThru -NoNewWindow
}

Write-Host ''
Write-Host "  Web app      http://localhost:$($ports.Web)   (opens automatically when ready)"
Write-Host "  API gateway  http://localhost:$($ports.Gateway)"
Write-Host "  Swagger      http://localhost:$($ports.Identity)/swagger  http://localhost:$($ports.Feedback)/swagger  http://localhost:$($ports.Analytics)/swagger"
Write-Host "  Seq logs     http://localhost:$($ports.Seq)"
Write-Host '  Logins       manager@cfs.local / Manager@12345   customer@cfs.local / Customer@12345   admin@cfs.local / Admin@12345'
Write-Host ''

$env:GATEWAY_PORT = $ports.Gateway
Push-Location client/feedback-ui
try {
  if (-not (Test-Path node_modules)) { npm ci --no-audit --no-fund }
  npx ng serve --port $ports.Web --open
}
finally {
  Pop-Location
  Write-Host 'Stopping the .NET services...'
  # /T stops the whole process tree ('dotnet run' starts the service as a child process).
  foreach ($process in $processes) { taskkill /PID $process.Id /T /F 2>$null | Out-Null }
  Write-Host 'Stopped. The Docker infrastructure is still running - use stop.bat to stop it.'
}
