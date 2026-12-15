#!/usr/bin/env bash
# Runs every .NET test project with coverage and produces an HTML report in ./coverage
set -euo pipefail
cd "$(dirname "$0")/.."
rm -rf TestResults coverage
dotnet tool restore
dotnet test CustomerFeedbackSystem.sln --settings coverage.runsettings --results-directory TestResults
dotnet reportgenerator -reports:"TestResults/**/coverage.cobertura.xml" -targetdir:coverage -reporttypes:"TextSummary;Html"
head -20 coverage/Summary.txt
echo "HTML report: coverage/index.html"
