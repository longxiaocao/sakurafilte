# Ensure the self-hosted perf gate stack (backend 5148 + Vite 5175) is live.
# WHY: GitHub Actions runner kills orphan child processes after each job, and IDE
#      background tasks end with the session, causing nightly Audit to fail at the
#      "Guard live perf stack" step with backend=0 frontend=0. Hosting the stack in
#      Windows Task Scheduler (current user, RunLevel Limited) keeps it alive across
#      both, without requiring administrator privileges.
$ErrorActionPreference = 'Stop'

function Test-HttpOk([string]$Url) {
  try { return ([int](curl.exe -s -o NUL -w "%{http_code}" $Url) -eq 200) } catch { return $false }
}

$backendOk = Test-HttpOk 'http://localhost:5148/health/ready'
$frontendOk = Test-HttpOk 'http://localhost:5175'
if ($backendOk -and $frontendOk) {
  Write-Host 'OK: perf gate stack already live (5148=200, 5175=200)'
  exit 0
}

$specs = @(
  @{ Name = 'SakuraPerfGateBackend5148'; Port = 5148; Script = (Join-Path $PSScriptRoot 'run-gate-backend.ps1'); Url = 'http://localhost:5148/health/ready' },
  @{ Name = 'SakuraPerfGateFrontend5175'; Port = 5175; Script = (Join-Path $PSScriptRoot 'run-gate-frontend.ps1'); Url = 'http://localhost:5175' }
)

foreach ($s in $specs) {
  $ok = Test-HttpOk $s.Url
  if ($ok) { continue }

  # Clear a stale listener on the gate port before (re)starting the scheduled task.
  Get-NetTCPConnection -LocalPort $s.Port -State Listen -ErrorAction SilentlyContinue |
    Select-Object -ExpandProperty OwningProcess -Unique |
    ForEach-Object { Stop-Process -Id $_ -Force -ErrorAction SilentlyContinue }

  $existing = Get-ScheduledTask -TaskName $s.Name -ErrorAction SilentlyContinue
  if ($null -eq $existing) {
    $action = New-ScheduledTaskAction -Execute 'powershell.exe' -Argument "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$($s.Script)`""
    $currentUser = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
    $trigger = New-ScheduledTaskTrigger -AtLogOn -User $currentUser
    $settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Seconds 0)
    Register-ScheduledTask -TaskName $s.Name -Action $action -Trigger $trigger -Settings $settings -RunLevel Limited -Force | Out-Null
    Write-Host "Created scheduled task: $($s.Name)"
  } else {
    try { Stop-ScheduledTask -TaskName $s.Name -ErrorAction Stop } catch {}
  }
  Start-ScheduledTask -TaskName $s.Name
  Write-Host "Started scheduled task: $($s.Name)"
}

for ($i = 0; $i -lt 60; $i++) {
  $be = Test-HttpOk 'http://localhost:5148/health/ready'
  $fe = Test-HttpOk 'http://localhost:5175'
  if ($be -and $fe) {
    Write-Host 'OK: perf gate stack live (5148=200, 5175=200)'
    exit 0
  }
  Start-Sleep -Seconds 2
}
throw 'perf gate stack failed to become ready within 120s'
