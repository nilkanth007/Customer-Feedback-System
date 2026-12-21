#!/usr/bin/env bash
# macOS/Linux version of start.bat: runs the three .NET microservices and the Angular website locally.
# Every setting comes from the microservices' own config files:
#   ports              src/Services/<Service>/<Service>.Api/Properties/launchSettings.json, client/feedback-ui/angular.json
#   connection strings src/Services/<Service>/<Service>.Api/appsettings.Development.json
# On macOS/Linux, Windows login (Trusted_Connection) does not work: set Server=...;User Id=...;Password=...
# in those connection strings. Stop everything with Ctrl+C.
set -euo pipefail
cd "$(dirname "$0")/.."

# First http:// port in a service's launchSettings.json applicationUrl.
port_of() { grep -m1 '"applicationUrl"' "$1/Properties/launchSettings.json" | grep -o 'http://[^";]*' | head -1 | sed 's/.*://; s/[^0-9].*//'; }

echo "Building the .NET solution..."
dotnet build CustomerFeedbackSystem.sln --nologo -v quiet

export ASPNETCORE_ENVIRONMENT=Development   # each service reads its appsettings.Development.json
pids=()
stop_all() { echo; echo "Stopping..."; for pid in "${pids[@]}"; do kill "$pid" 2>/dev/null || true; done; }
trap stop_all EXIT INT TERM
mkdir -p logs
ports=()
for name in Identity Feedback Analytics; do
  dir="src/Services/$name/$name.Api"
  port=$(port_of "$dir")
  ports+=("$port")
  echo "Starting $name.Api on port $port (log: logs/$name.Api.log)"
  (cd "$dir" && ASPNETCORE_URLS="http://localhost:$port" dotnet "bin/Debug/net10.0/$name.Api.dll") > "logs/$name.Api.log" 2>&1 &
  pids+=($!)
done

echo "Waiting for the services to be ready..."
for port in "${ports[@]}"; do
  until curl -sf "http://localhost:$port/health/ready" >/dev/null; do sleep 2; done
done

cd client/feedback-ui
if [ ! -f node_modules/.package-lock.json ] || [ ! -f node_modules/@angular/build/package.json ] || [ package-lock.json -nt node_modules/.package-lock.json ]; then
  echo "Installing the website packages..."
  npm ci --no-audit --no-fund
fi
echo
echo "  Website   http://localhost:$(grep -o '"port": *[0-9]*' angular.json | head -1 | grep -o '[0-9]*$')"
echo "  APIs      http://localhost:${ports[0]}/swagger  http://localhost:${ports[1]}/swagger  http://localhost:${ports[2]}/swagger"
echo
NG_CLI_ANALYTICS=false npx ng serve
