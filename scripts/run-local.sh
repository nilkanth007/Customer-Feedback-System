#!/usr/bin/env bash
# Runs the infrastructure in Docker and the .NET services + Angular app directly on this machine
# (hot reload friendly). Stop everything with Ctrl+C.
set -euo pipefail
cd "$(dirname "$0")/.."
[ -f .env ] || cp .env.example .env

echo "Starting SQL Server, Redis, RabbitMQ and Seq..."
docker compose up -d sqlserver redis rabbitmq seq
echo "Waiting for SQL Server and RabbitMQ to become healthy..."
until [ "$(docker inspect -f '{{.State.Health.Status}}' "$(docker compose ps -q sqlserver)")" = "healthy" ] && \
      [ "$(docker inspect -f '{{.State.Health.Status}}' "$(docker compose ps -q rabbitmq)")" = "healthy" ]; do sleep 3; done

# Build once up front: four parallel 'dotnet run' builds would fight over the shared project outputs.
echo "Building the .NET solution..."
dotnet build CustomerFeedbackSystem.sln --nologo -v quiet

pids=()
stop_all() {
  echo; echo "Stopping..."
  for pid in "${pids[@]}"; do pkill -TERM -P "$pid" 2>/dev/null || true; kill "$pid" 2>/dev/null || true; done
}
trap stop_all EXIT INT TERM
mkdir -p logs
for project in src/Services/Identity/Identity.Api src/Services/Feedback/Feedback.Api src/Services/Analytics/Analytics.Api src/Gateway/ApiGateway; do
  name=$(basename "$project")
  echo "Starting $name (log: logs/$name.log)"
  dotnet run --no-build --project "$project" > "logs/$name.log" 2>&1 &
  pids+=($!)
done

if [ ! -d client/feedback-ui/node_modules ]; then (cd client/feedback-ui && npm ci); fi
(cd client/feedback-ui && npx ng serve --port 4200) &
pids+=($!)

cat <<INFO

  Web app      http://localhost:4200
  API gateway  http://localhost:5100
  Swagger      http://localhost:5101/swagger  (identity)  :5102 (feedback)  :5103 (analytics)
  Seq logs     http://localhost:5341
  RabbitMQ     http://localhost:15672
  Logins       customer@cfs.local / Customer@12345    manager@cfs.local / Manager@12345    admin@cfs.local / Admin@12345

INFO
wait
