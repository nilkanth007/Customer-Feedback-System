# Development mode on Windows: infrastructure in Docker, .NET services and the Angular dev server as local processes.
# Usually started through start-dev.bat. Press Ctrl+C to stop; the services are stopped too.
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
if (-not (Test-Path .env)) { Copy-Item .env.example .env }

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

New-Item -ItemType Directory -Force logs | Out-Null
$projects = 'src/Services/Identity/Identity.Api', 'src/Services/Feedback/Feedback.Api', 'src/Services/Analytics/Analytics.Api', 'src/Gateway/ApiGateway'
$processes = foreach ($project in $projects) {
  $name = Split-Path $project -Leaf
  Write-Host "Starting $name (log: logs\$name.log)"
  Start-Process dotnet -ArgumentList "run --no-build --project $project" `
    -RedirectStandardOutput "logs/$name.log" -RedirectStandardError "logs/$name.err.log" -PassThru -NoNewWindow
}

Write-Host ''
Write-Host '  Web app      http://localhost:4200   (opens automatically when ready)'
Write-Host '  API gateway  http://localhost:5100'
Write-Host '  Swagger      http://localhost:5101/swagger  :5102/swagger  :5103/swagger'
Write-Host '  Seq logs     http://localhost:5341'
Write-Host '  Logins       customer@cfs.local / Customer@12345   manager@cfs.local / Manager@12345   admin@cfs.local / Admin@12345'
Write-Host ''

Push-Location client/feedback-ui
try {
  if (-not (Test-Path node_modules)) { npm ci --no-audit --no-fund }
  npx ng serve --port 4200 --open
}
finally {
  Pop-Location
  Write-Host 'Stopping the .NET services...'
  # /T stops the whole process tree ('dotnet run' starts the service as a child process).
  foreach ($process in $processes) { taskkill /PID $process.Id /T /F 2>$null | Out-Null }
  Write-Host 'Stopped. The Docker infrastructure is still running - use stop.bat to stop it.'
}
