#!/usr/bin/env bash
# macOS/Linux equivalent of start.bat: runs the three .NET microservices and the Angular website locally.
# Needs .NET 10, Node.js and a SQL Server you can reach: set SQL_SERVER (and SQL_USER/SQL_PASSWORD) in .env.
# Stop everything with Ctrl+C.
set -euo pipefail
cd "$(dirname "$0")/.."
[ -f .env ] || cp .env.example .env
set -a; . ./.env; set +a

WEB=${WEB_PORT:-18080}; IDENTITY=${IDENTITY_PORT:-18101}; FEEDBACK=${FEEDBACK_PORT:-18102}; ANALYTICS=${ANALYTICS_PORT:-18103}
: "${SQL_SERVER:?Set SQL_SERVER in .env (for example localhost,1433)}"
if [ -n "${SQL_USER:-}" ]; then AUTH="User Id=$SQL_USER;Password=${SQL_PASSWORD:-}"; else AUTH="Trusted_Connection=True"; fi
conn() { echo "Server=$SQL_SERVER;Database=$1;$AUTH;TrustServerCertificate=True;Encrypt=True;Max Pool Size=8"; }

echo "Building the .NET solution..."
dotnet build CustomerFeedbackSystem.sln --nologo -v quiet

export ASPNETCORE_ENVIRONMENT=Development
export Jwt__SigningKey="$JWT_SIGNING_KEY" Messaging__ConnectionString="$(conn CFS_Messaging)"

pids=()
stop_all() { echo; echo "Stopping..."; for pid in "${pids[@]}"; do kill "$pid" 2>/dev/null || true; done; }
trap stop_all EXIT INT TERM
mkdir -p logs
start() { # name dir port [KEY=VALUE...]
  local name=$1 dir=$2 port=$3; shift 3
  echo "Starting $name on port $port (log: logs/$name.log)"
  (cd "$dir" && env ASPNETCORE_URLS="http://localhost:$port" "$@" dotnet "bin/Debug/net10.0/$name.dll") > "logs/$name.log" 2>&1 &
  pids+=($!)
}
start Identity.Api src/Services/Identity/Identity.Api "$IDENTITY" \
  ConnectionStrings__IdentityDb="$(conn CFS_Identity)" Encryption__EmailHashKey="$EMAIL_HASH_KEY" \
  Seed__Users__0__Email="$ADMIN_EMAIL" Seed__Users__0__Password="$ADMIN_PASSWORD" \
  Seed__Users__1__Email="$MANAGER_EMAIL" Seed__Users__1__Password="$MANAGER_PASSWORD"
start Feedback.Api src/Services/Feedback/Feedback.Api "$FEEDBACK" \
  ConnectionStrings__FeedbackDb="$(conn CFS_Feedback)" Seed__SampleFeedbackCount="${SAMPLE_FEEDBACK_COUNT:-200}"
start Analytics.Api src/Services/Analytics/Analytics.Api "$ANALYTICS" ConnectionStrings__AnalyticsDb="$(conn CFS_Analytics)"

echo "Waiting for the services to be ready..."
for port in "$IDENTITY" "$FEEDBACK" "$ANALYTICS"; do
  until curl -sf "http://localhost:$port/health/ready" >/dev/null; do sleep 2; done
done

if [ ! -d client/feedback-ui/node_modules ]; then (cd client/feedback-ui && npm ci); fi
cat <<INFO

  Website   http://localhost:$WEB
  APIs      http://localhost:$IDENTITY/swagger  http://localhost:$FEEDBACK/swagger  http://localhost:$ANALYTICS/swagger
  Logins    manager@cfs.local / Manager@12345   customer@cfs.local / Customer@12345   admin@cfs.local / Admin@12345

INFO
cd client/feedback-ui && IDENTITY_PORT="$IDENTITY" FEEDBACK_PORT="$FEEDBACK" ANALYTICS_PORT="$ANALYTICS" npx ng serve --port "$WEB"
