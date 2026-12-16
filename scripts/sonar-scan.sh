#!/usr/bin/env bash
# Runs SonarQube analysis of the .NET solution against a SonarQube server (or SonarCloud).
#   Get a token in SonarQube (My Account > Security), then:
#   SONAR_TOKEN=<token> SONAR_HOST_URL=http://your-sonarqube:9000 ./scripts/sonar-scan.sh
set -euo pipefail
cd "$(dirname "$0")/.."
: "${SONAR_TOKEN:?Set SONAR_TOKEN (create one in SonarQube: My Account > Security)}"
SONAR_HOST_URL="${SONAR_HOST_URL:-http://localhost:9000}"

dotnet tool restore
dotnet tool update --global dotnet-sonarscanner >/dev/null 2>&1 || dotnet tool install --global dotnet-sonarscanner
export PATH="$PATH:$HOME/.dotnet/tools"

rm -rf TestResults
dotnet sonarscanner begin /k:"customer-feedback-system" /d:sonar.host.url="$SONAR_HOST_URL" /d:sonar.token="$SONAR_TOKEN" \
  /d:sonar.cs.opencover.reportsPaths="TestResults/**/coverage.opencover.xml" \
  /d:sonar.coverage.exclusions="**/Migrations/**,**/Program.cs,tests/**,client/**"
dotnet build CustomerFeedbackSystem.sln -c Release
dotnet test CustomerFeedbackSystem.sln -c Release --no-build --settings coverage.runsettings --results-directory TestResults
dotnet sonarscanner end /d:sonar.token="$SONAR_TOKEN"
echo "Analysis uploaded - open $SONAR_HOST_URL/dashboard?id=customer-feedback-system"
