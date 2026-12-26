#!/usr/bin/env bash
# macOS/Linux version of start.bat: runs Redis (Garnet), the three .NET microservices, the API gateway and
# the Angular website locally. Every setting comes from the projects' own config files:
#   ports              Properties/launchSettings.json of each service and of src/Gateway/ApiGateway, client/feedback-ui/angular.json
#   connection strings src/Services/<Service>/<Service>.Api/appsettings.Development.json (database, queue, Redis)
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

# Redis: start Garnet (a local .NET tool) on the port in the Feedback service's Redis connection string,
# unless something already listens there. Without it the services use their in-memory cache.
redis_port=$(grep -A3 '"Redis"' src/Services/Feedback/Feedback.Api/appsettings.Development.json | grep -o 'localhost:[0-9]*' | head -1 | cut -d: -f2)
if [ -n "$redis_port" ] && ! (exec 3<>"/dev/tcp/127.0.0.1/$redis_port") 2>/dev/null; then
  dotnet tool restore >/dev/null
  garnet_version=$(grep -A1 '"garnet-server"' dotnet-tools.json | grep -o '[0-9][0-9.]*')
  garnet_dll=$(find "${NUGET_PACKAGES:-$HOME/.nuget/packages}/garnet-server/$garnet_version" -name GarnetServer.dll 2>/dev/null | head -1)
  if [ -n "$garnet_dll" ]; then
    echo "Starting Redis (Garnet) on port $redis_port (log: logs/Garnet.log)"
    dotnet "$garnet_dll" --port "$redis_port" --bind 127.0.0.1 --memory 256m --index 16m > logs/Garnet.log 2>&1 &
    pids+=($!)
    sleep 3
  else
    echo "Garnet is not installed - the services use their in-memory cache."
  fi
fi

ports=()
start_program() { # name folder
  local port; port=$(port_of "$2")
  ports+=("$port")
  echo "Starting $1 on port $port (log: logs/$1.log)"
  (cd "$2" && ASPNETCORE_URLS="http://localhost:$port" dotnet "bin/Debug/net10.0/$1.dll") > "logs/$1.log" 2>&1 &
  pids+=($!)
}
for name in Identity Feedback Analytics; do start_program "$name.Api" "src/Services/$name/$name.Api"; done
start_program ApiGateway src/Gateway/ApiGateway   # last: it is ready only when the services are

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
echo "  Gateway   http://localhost:${ports[3]}   (every /api call goes through it; rate limited)"
echo "  APIs      http://localhost:${ports[0]}/swagger  http://localhost:${ports[1]}/swagger  http://localhost:${ports[2]}/swagger"
echo
NG_CLI_ANALYTICS=false npx ng serve
