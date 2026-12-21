# Shows what is in the message queue (database CFS_Messaging). Used by queue-status.bat.
# Normally everything is 0: messages are removed as soon as the Analytics service has handled them.
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
. (Join-Path $PSScriptRoot 'local-settings.ps1')

function Show-Query([System.Data.SqlClient.SqlConnection]$connection, [string]$sql) {
  $command = $connection.CreateCommand()
  $command.CommandText = $sql
  $table = New-Object System.Data.DataTable
  [void](New-Object System.Data.SqlClient.SqlDataAdapter $command).Fill($table)
  # Plain objects format the same way in Windows PowerShell and PowerShell 7.
  return @(foreach ($row in $table.Rows) {
    $values = [ordered]@{}
    foreach ($column in $table.Columns) { $values[$column.ColumnName] = $row[$column] }
    [pscustomobject]$values
  })
}

# The queue's connection string, from the Feedback service's appsettings.Development.json.
$queueConnectionString = ($services | Where-Object { $_.ConnectionStrings.Contains('Messaging.ConnectionString') } | Select-Object -First 1).ConnectionStrings['Messaging.ConnectionString']
$sqlServer = Get-SqlServerName $queueConnectionString
$connection = New-Object System.Data.SqlClient.SqlConnection $queueConnectionString
try { $connection.Open() }
catch { throw "Cannot open the message queue database $(Get-DatabaseName $queueConnectionString) on $sqlServer. Run start.bat at least once first. ($($_.Exception.Message))" }
try {
  Write-Host "Message queue on $sqlServer at $(Get-Date -Format 'HH:mm:ss')"
  Show-Query $connection @"
SELECT q.Queue,
       (SELECT COUNT(*) FROM messaging.Messages m WHERE m.Queue = q.Queue AND m.DeadLetteredAtUtc IS NULL) AS Waiting,
       (SELECT COUNT(*) FROM messaging.Messages m WHERE m.Queue = q.Queue AND m.DeadLetteredAtUtc IS NOT NULL) AS DeadLettered
FROM (SELECT DISTINCT Queue FROM messaging.Subscriptions) q
"@ | Format-Table -AutoSize | Out-String -Width 200 | Write-Host
  $messages = Show-Query $connection @"
SELECT TOP (10) RoutingKey AS Event, DeliveryCount AS Attempts, EnqueuedAtUtc AS QueuedAtUtc,
       CASE WHEN DeadLetteredAtUtc IS NULL THEN 'waiting' ELSE 'dead-lettered' END AS State, LastError
FROM messaging.Messages ORDER BY Id
"@
  if ($messages.Count -eq 0) { Write-Host 'No messages in the queue - everything has been delivered.' }
  else { Write-Host 'Oldest messages:'; $messages | Format-Table -AutoSize -Wrap | Out-String -Width 200 | Write-Host }
}
finally { $connection.Dispose() }
