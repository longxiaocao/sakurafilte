# Ensure local GitHub CONNECT proxy is live for self-hosted runner checkouts.
# WHY: runner DNS intermittently resolves github.com to poisoned IPs (e.g.
#      57.155.223.240 / 20.247.166.64), breaking actions/checkout with curl 28.
#      The proxy itself probes official GitHub IPs via TLS and tunnels git traffic.
#      Hosted by Task Scheduler so it survives runner job cleanup.
$ErrorActionPreference = 'Stop'
$taskName = 'SakuraGithubConnectProxy'
$script = Join-Path $PSScriptRoot 'github-connect-proxy.py'

# Scope proxy strictly to github.com HTTPS; keep OpenSSL TLS backend.
& git config --global http.https://github.com/.proxy 'http://127.0.0.1:18924'
& git config --global http.sslBackend 'openssl'

if (Get-NetTCPConnection -LocalPort 18924 -State Listen -ErrorAction SilentlyContinue) {
  Write-Host 'OK: github connect proxy already listening on 18924'
  exit 0
}

$existing = Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
if ($null -eq $existing) {
  $py = (Get-Command python -ErrorAction Stop).Source
  $action = New-ScheduledTaskAction -Execute $py -Argument "`"$script`""
  $currentUser = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
  $trigger = New-ScheduledTaskTrigger -AtLogOn -User $currentUser
  $settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Seconds 0) -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1)
  Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger -Settings $settings -RunLevel Limited -Force | Out-Null
  Write-Host "Created scheduled task: $taskName"
} else {
  try { Stop-ScheduledTask -TaskName $taskName -ErrorAction Stop } catch {}
}
Start-ScheduledTask -TaskName $taskName

for ($i = 0; $i -lt 30; $i++) {
  if (Get-NetTCPConnection -LocalPort 18924 -State Listen -ErrorAction SilentlyContinue) {
    Write-Host 'OK: github connect proxy live on 18924'
    exit 0
  }
  Start-Sleep -Seconds 1
}
throw 'github connect proxy failed to listen on 18924'
