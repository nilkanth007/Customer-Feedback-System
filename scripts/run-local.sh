#!/usr/bin/env bash
# Development mode on macOS/Linux: infrastructure in Docker, .NET services and the Angular dev server as
# local processes. Every port and password comes from .env. Stop everything with Ctrl+C.
set -euo pipefail
cd "$(dirname "$0")/.."
[ -f .env ] || cp .env.example .env
set -a; . ./.env; set +a

WEB=${DEV_WEB_PORT:-18200}; GATEWAY=${GATEWAY_PORT:-18100}
IDENTITY=${IDENTITY_PORT:-18101}; FEEDBACK=${FEEDBACK_PORT:-18102}; ANALYTICS=${ANALYTICS_PORT:-18103}
SQL=${SQL_PORT:-18433}; REDIS=${REDIS_PORT:-18379}; RABBIT=${RABBITMQ_PORT:-18672}; SEQ=${SEQ_PORT:-18341}
conn() { echo "Server=localhost,$SQL;Database=$1;User Id=sa;Password=$SQL_SA_PASSWORD;TrustServerCertificate=True;Encrypt=True"; }

echo "Starting SQL Server, Redis, RabbitMQ and Seq..."
docker compose up -d sqlserver redis rabbitmq seq
echo "Waiting for SQL Server and RabbitMQ to become healthy..."
until [ "$(docker inspect -f '{{.State.Health.Status}}' "$(docker compose ps -q sqlserver)")" = "healthy" ] && \
      [ "$(docker inspect -f '{{.State.Health.Status}}' "$(docker compose ps -q rabbitmq)")" = "healthy" ]; do sleep 3; done

# Build once up front: four parallel 'dotnet run' builds would fight over the shared project outputs.
echo "Building the .NET solution..."
dotnet build CustomerFeedbackSystem.sln --nologo -v quiet

export ASPNETCORE_ENVIRONMENT=Development
export Jwt__SigningKey="$JWT_SIGNING_KEY" Redis__ConnectionString="localhost:$REDIS,abortConnect=false"
export RabbitMq__Port="$RABBIT" RabbitMq__UserName="$RABBITMQ_USER" RabbitMq__Password="$RABBITMQ_PASSWORD"
export Serilog__WriteTo__2__Args__serverUrl="http://localhost:$SEQ"

pids=()
stop_all() {
  echo; echo "Stopping..."
  for pid in "${pids[@]}"; do pkill -TERM -P "$pid" 2>/dev/null || true; kill "$pid" 2>/dev/null || true; done
}
trap stop_all EXIT INT TERM
mkdir -p logs
start() { # name project port [KEY=VALUE...]
  local name=$1 project=$2 port=$3; shift 3
  echo "Starting $name on port $port (log: logs/$name.log)"
  env ASPNETCORE_URLS="http://localhost:$port" "$@" dotnet run --no-build --no-launch-profile --project "$project" > "logs/$name.log" 2>&1 &
  pids+=($!)
}
start Identity.Api src/Services/Identity/Identity.Api "$IDENTITY" \
  ConnectionStrings__IdentityDb="$(conn CFS_Identity)" Encryption__EmailHashKey="$EMAIL_HASH_KEY" \
  Seed__Users__0__Email="$ADMIN_EMAIL" Seed__Users__0__Password="$ADMIN_PASSWORD" \
  Seed__Users__1__Email="$MANAGER_EMAIL" Seed__Users__1__Password="$MANAGER_PASSWORD"
start Feedback.Api src/Services/Feedback/Feedback.Api "$FEEDBACK" \
  ConnectionStrings__FeedbackDb="$(conn CFS_Feedback)" Seed__SampleFeedbackCount="${SAMPLE_FEEDBACK_COUNT:-200}"
start Analytics.Api src/Services/Analytics/Analytics.Api "$ANALYTICS" ConnectionStrings__AnalyticsDb="$(conn CFS_Analytics)"
start ApiGateway src/Gateway/ApiGateway "$GATEWAY" \
  ReverseProxy__Clusters__identity__Destinations__d1__Address="http://localhost:$IDENTITY/" \
  ReverseProxy__Clusters__feedback__Destinations__d1__Address="http://localhost:$FEEDBACK/" \
  ReverseProxy__Clusters__analytics__Destinations__d1__Address="http://localhost:$ANALYTICS/" \
  Cors__AllowedOrigins__0="http://localhost:$WEB"

if [ ! -d client/feedback-ui/node_modules ]; then (cd client/feedback-ui && npm ci); fi
(cd client/feedback-ui && GATEWAY_PORT="$GATEWAY" npx ng serve --port "$WEB") &
pids+=($!)

cat <<INFO

  Web app      http://localhost:$WEB
  API gateway  http://localhost:$GATEWAY
  Swagger      http://localhost:$IDENTITY/swagger  http://localhost:$FEEDBACK/swagger  http://localhost:$ANALYTICS/swagger
  Seq logs     http://localhost:$SEQ
  RabbitMQ     http://localhost:${RABBITMQ_UI_PORT:-18673}
  Logins       manager@cfs.local / Manager@12345   customer@cfs.local / Customer@12345   admin@cfs.local / Admin@12345

INFO
wait
