# Shared by the scripts in this folder. Every setting comes from the microservices' own config files:
#   service ports      - src/Services/<Service>/<Service>.Api/Properties/launchSettings.json   (applicationUrl)
#   connection strings - src/Services/<Service>/<Service>.Api/appsettings.Development.json     (ConnectionStrings, Messaging)
#   website port       - client/feedback-ui/angular.json                                       (serve > options > port)
#   Redis              - each service's appsettings.Development.json                           (Redis: Enabled, ConnectionString)
#   gateway routes     - src/Gateway/ApiGateway/appsettings.Development.json                   (ReverseProxy: Clusters)
# Dot-source it from the project folder:  . (Join-Path $PSScriptRoot 'local-settings.ps1')
$onWindows = $env:OS -eq 'Windows_NT'

function Read-JsonFile([string]$path) {
  if (-not (Test-Path $path)) { throw "Missing file $path" }
  try { return Get-Content $path -Raw | ConvertFrom-Json }
  catch { throw "$path is not valid JSON: $($_.Exception.Message)" }
}

# The first http:// address in applicationUrl, e.g. "http://localhost:18101" -> 18101.
function Get-LaunchPort([string]$projectDir) {
  $file = Join-Path $projectDir 'Properties/launchSettings.json'
  foreach ($launchProfile in (Read-JsonFile $file).profiles.PSObject.Properties) {
    foreach ($url in "$($launchProfile.Value.applicationUrl)".Split(';')) {
      if ($url.Trim() -match '^http://[^/]+:(\d+)') { return [int]$Matches[1] }
    }
  }
  throw "No http:// applicationUrl found in $file"
}

# Parts of a connection string, without depending on a particular SQL client library.
function Get-ConnectionPart([string]$connectionString, [string[]]$names) {
  foreach ($part in $connectionString.Split(';')) {
    $pair = $part.Split('=', 2)
    if ($pair.Count -eq 2 -and $names -contains $pair[0].Trim().ToLowerInvariant()) { return $pair[1].Trim() }
  }
  return ''
}
function Get-SqlServerName([string]$cs) { Get-ConnectionPart $cs @('server', 'data source', 'address', 'addr', 'network address') }
function Get-DatabaseName([string]$cs) { Get-ConnectionPart $cs @('database', 'initial catalog') }
function Get-LoginDescription([string]$cs) {
  $user = Get-ConnectionPart $cs @('user id', 'uid', 'user')
  if ($user) { return "login $user" } else { return 'Windows login' }
}
# The same connection, pointed at the master database (to create or delete databases).
function Get-MasterConnectionString([string]$cs) {
  $parts = @($cs.Split(';') | Where-Object { $_.Trim() -and $_.Split('=', 2)[0].Trim().ToLowerInvariant() -notin @('database', 'initial catalog') })
  return (($parts + 'Database=master') -join ';')
}

# ---- The three microservices and the gateway, with their settings ------------------------------
$services = @(
  @{ Name = 'Identity.Api';  Dir = 'src/Services/Identity/Identity.Api';   Keys = @('ConnectionStrings.IdentityDb') },
  @{ Name = 'Feedback.Api';  Dir = 'src/Services/Feedback/Feedback.Api';   Keys = @('ConnectionStrings.FeedbackDb', 'Messaging.ConnectionString') },
  @{ Name = 'Analytics.Api'; Dir = 'src/Services/Analytics/Analytics.Api'; Keys = @('ConnectionStrings.AnalyticsDb', 'Messaging.ConnectionString') },
  # The gateway starts last: it is ready only when it can reach the three services.
  @{ Name = 'ApiGateway';    Dir = 'src/Gateway/ApiGateway';               Keys = @() }
)
foreach ($service in $services) {
  $service.Port = Get-LaunchPort $service.Dir
  $service.SettingsFile = Join-Path $service.Dir 'appsettings.Development.json'
  $settings = Read-JsonFile $service.SettingsFile
  $service.Settings = $settings
  $service.ConnectionStrings = [ordered]@{}
  foreach ($key in $service.Keys) {
    $section, $name = $key.Split('.')
    $value = $settings.$section.$name
    if (-not $value) { throw "$key is empty in $($service.SettingsFile). Put your SQL Server connection string there." }
    $service.ConnectionStrings[$key] = $value
  }
}
$webPort = [int](Read-JsonFile 'client/feedback-ui/angular.json').projects.'feedback-ui'.architect.serve.options.port

$gateway = $services | Where-Object { $_.Name -eq 'ApiGateway' }

# Redis servers the services use (normally Redis in Docker on localhost:18379), as host and port.
$redisEndpoints = @($services | Where-Object { $_.Settings.Redis -and $_.Settings.Redis.Enabled } | ForEach-Object {
    $endpoint = "$($_.Settings.Redis.ConnectionString)".Split(',')[0].Trim()
    $hostName, $portText = $endpoint.Split(':', 2)
    [pscustomobject]@{ Host = $hostName; Port = if ($portText) { [int]$portText } else { 6379 }; File = $_.SettingsFile }
  } | Sort-Object Host, Port -Unique)

# Every distinct connection string, e.g. for resetting the databases.
$allConnectionStrings = @($services | ForEach-Object { $_.ConnectionStrings.Values }) | Select-Object -Unique
