# Windows equivalent of run-local.sh: infrastructure in Docker, services and Angular app as local processes.
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
if (-not (Test-Path .env)) { Copy-Item .env.example .env }

Write-Host 'Starting SQL Server, Redis, RabbitMQ and Seq...'
docker compose up -d sqlserver redis rabbitmq seq
do {
  Start-Sleep -Seconds 3
  $sql = docker inspect -f '{{.State.Health.Status}}' (docker compose ps -q sqlserver)
  $mq = docker inspect -f '{{.State.Health.Status}}' (docker compose ps -q rabbitmq)
} until ($sql -eq 'healthy' -and $mq -eq 'healthy')

New-Item -ItemType Directory -Force logs | Out-Null
$projects = 'src/Services/Identity/Identity.Api', 'src/Services/Feedback/Feedback.Api', 'src/Services/Analytics/Analytics.Api', 'src/Gateway/ApiGateway'
$processes = foreach ($project in $projects) {
  $name = Split-Path $project -Leaf
  Write-Host "Starting $name (log: logs/$name.log)"
  Start-Process dotnet -ArgumentList "run --project $project" -RedirectStandardOutput "logs/$name.log" -RedirectStandardError "logs/$name.err.log" -PassThru -NoNewWindow
}

Push-Location client/feedback-ui
if (-not (Test-Path node_modules)) { npm ci }
Write-Host 'Web app: http://localhost:4200  (customer@cfs.local / Customer@12345, manager@cfs.local / Manager@12345)'
try { npx ng serve --port 4200 }
finally { Pop-Location; $processes | Stop-Process -ErrorAction SilentlyContinue }
