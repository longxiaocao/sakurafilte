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

# Gate identity probe: prove that whatever listens on 5175 really proxies to the
# gate backend 5148 (and not to some other stack).
# WHY: 5175 is BOTH the documented local dev port and the gate frontend port, so a
#   stray `npm run dev` can end up owning it. A plain HTTP 200 on 5175 does NOT
#   identify the server: observed 2026-12-30, a leftover dev server proxied /api
#   to the E2E stack (55148), whose catalog is empty and whose admin password
#   differs -> the audit reported 19 admin routes redirected to /login plus empty
#   machine-type/search data, i.e. a 10-minute misleading failure.
#   The gate admin credential only validates against the gate backend (the E2E
#   stack answers 401 for it), so a successful login THROUGH 5175 proves identity.
#   When ADMIN_PWD is absent (manual invocation) the probe is skipped, preserving
#   the previous behaviour.
$script:IdentityProbeReported = $false
function Test-GateIdentity {
  if ([string]::IsNullOrWhiteSpace($env:ADMIN_PWD)) { return $true }
  try {
    $payload = @{ username = 'admin'; password = $env:ADMIN_PWD } | ConvertTo-Json -Compress
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($payload)
    $resp = Invoke-RestMethod -Uri 'http://localhost:5175/api/auth/login' -Method Post `
      -ContentType 'application/json' -Body $bytes -TimeoutSec 20
    $ok = ($null -ne $resp) -and (-not [string]::IsNullOrWhiteSpace($resp.accessToken))
    if (-not $ok -and -not $script:IdentityProbeReported) {
      Write-Host 'gate identity probe: login through 5175 returned no access token'
      $script:IdentityProbeReported = $true
    }
    return $ok
  } catch {
    if (-not $script:IdentityProbeReported) {
      Write-Host "gate identity probe failed: $($_.Exception.Message)"
      $script:IdentityProbeReported = $true
    }
    return $false
  }
}

# Restart the gate frontend task, first evicting whatever else holds port 5175.
# WHY: a stale listener (often a leftover dev server) that answers 200 on 5175
#   would otherwise satisfy every HTTP-only health check and keep the gate stack
#   misidentified; evicting it restores the gate as the sole owner of the port.
function Restart-GateFrontend([string]$TaskName, [int]$Port) {
  try { Stop-ScheduledTask -TaskName $TaskName -ErrorAction Stop } catch {}
  Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue |
    Select-Object -ExpandProperty OwningProcess -Unique |
    ForEach-Object { Stop-Process -Id $_ -Force -ErrorAction SilentlyContinue }
  Start-ScheduledTask -TaskName $TaskName
  Write-Host "Restarted scheduled task: $TaskName"
}

$backendOk = Test-HttpOk 'http://localhost:5148/health/ready'
$frontendOk = Test-HttpOk 'http://localhost:5175'
$identityOk = $frontendOk -and (Test-GateIdentity)
if ($backendOk -and $frontendOk -and $identityOk) {
  Write-Host 'OK: perf gate stack already live (5148=200, 5175=200, gate identity verified)'
  exit 0
}

$specs = @(
  @{ Name = 'SakuraPerfGateBackend5148'; Port = 5148; Script = (Join-Path $PSScriptRoot 'run-gate-backend.ps1'); Url = 'http://localhost:5148/health/ready' },
  @{ Name = 'SakuraPerfGateFrontend5175'; Port = 5175; Script = (Join-Path $PSScriptRoot 'run-gate-frontend.ps1'); Url = 'http://localhost:5175' }
)

foreach ($s in $specs) {
  $ok = Test-HttpOk $s.Url
  # The frontend must not merely answer 200: it must be the gate frontend.
  if ($s.Name -eq 'SakuraPerfGateFrontend5175' -and $ok) {
    $ok = Test-GateIdentity
    if (-not $ok) { Write-Host "Port 5175 answers HTTP but fails the gate identity probe; evicting it." }
  }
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
    if (Test-GateIdentity) {
      Write-Host 'OK: perf gate stack live (5148=200, 5175=200, gate identity verified)'
      exit 0
    }
    # HTTP is fine but the identity is not: the port is held by a foreign server.
    Restart-GateFrontend 'SakuraPerfGateFrontend5175' 5175
    $script:IdentityProbeReported = $false
  }
  Start-Sleep -Seconds 2
}
throw 'perf gate stack failed to become ready within 120s'
