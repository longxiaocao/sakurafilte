# 确保自托管 runner 可稳定访问 github.com（供 checkout 前调用）
#
# WHY: 本机 DNS 会间歇将 github.com 解析到不可达 IP，导致 actions/checkout 的
#   git fetch 报 curl 28 或 CONNECT tunnel failed 502（假红，与代码无关）。
#   策略：直连优先；仅当直连失败时启用 CONNECT 代理（计划任务常驻，动态 DNS +
#   TLS 探测挑选健康 GitHub IP），避免网络切换后代理超时成为 CI 单点。
#   本脚本幂等，供所有 self-hosted workflow 复用。
#
# 注意: 在 checkout 之前执行，因此必须从 runner 本机固定路径读取脚本，
#   不能使用 $PSScriptRoot（此时工作区尚未检出）。

$ErrorActionPreference = 'Stop'
$proxyPort = 18924
$taskName = 'SakuraGithubConnectProxy'
$proxyScript = 'F:/sakurafilter-real/scripts/github-connect-proxy.py'
$probeUrl = 'https://github.com/longxiaocao/sakurafilte.git'

# PowerShell 5.1 在 ErrorActionPreference=Stop 时, git 写 stderr 会抛出 NativeCommandError
# 中断流程, 因此探测期间临时恢复 Continue, 确保完整执行重试。
$oldEap = $ErrorActionPreference
$ErrorActionPreference = 'Continue'
try {
    & git -c "http.https://github.com/.proxy=" ls-remote $probeUrl HEAD 2>$null | Out-Null
    $directOk = ($LASTEXITCODE -eq 0)
} finally {
    $ErrorActionPreference = $oldEap
}
if ($directOk) {
    & git config --global --unset http.https://github.com/.proxy 2>$null | Out-Null
    Write-Host "OK: GitHub direct connection healthy; proxy bypassed"
    exit 0
}

& git config --global http.https://github.com/.proxy "http://127.0.0.1:$proxyPort"
& git config --global http.sslBackend 'openssl'

# 直连失败说明网络劣化：若计划任务已存在则重启以加载最新脚本与动态 DNS 池
$existing = Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
if ($null -ne $existing) {
    try { Stop-ScheduledTask -TaskName $taskName -ErrorAction Stop } catch {}
    Start-ScheduledTask -TaskName $taskName
}

$listening = Get-NetTCPConnection -LocalPort $proxyPort -State Listen -ErrorAction SilentlyContinue
if (-not $listening) {
    if ($null -eq $existing) {
        $py = (Get-Command python -ErrorAction Stop).Source
        $action = New-ScheduledTaskAction -Execute $py -Argument "`"$proxyScript`""
        $user = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
        $trigger = New-ScheduledTaskTrigger -AtLogOn -User $user
        $settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Seconds 0) -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1)
        Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger -Settings $settings -RunLevel Limited -Force | Out-Null
    }
    Start-ScheduledTask -TaskName $taskName
    for ($i = 0; $i -lt 30; $i++) {
        if (Get-NetTCPConnection -LocalPort $proxyPort -State Listen -ErrorAction SilentlyContinue) { break }
        Start-Sleep -Seconds 1
    }
}

if (-not (Get-NetTCPConnection -LocalPort $proxyPort -State Listen -ErrorAction SilentlyContinue)) {
    throw "github connect proxy not listening on $proxyPort"
}

# WHY: 端口监听不等于健康 IP 预热完成；先做带重试的连通性校验，避免 checkout 首个 fetch 撞上冷启动 502。
#   PowerShell 5.1 在 ErrorActionPreference=Stop 时, git 写 stderr 会直接抛出 NativeCommandError
#   中断循环, 因此校验期间临时恢复 Continue, 确保真正完成全部重试。
$reachable = $false
$oldEap = $ErrorActionPreference
$ErrorActionPreference = 'Continue'
try {
    for ($i = 0; $i -lt 12; $i++) {
        & git ls-remote 'https://github.com/longxiaocao/sakurafilte.git' HEAD 2>$null | Out-Null
        if ($LASTEXITCODE -eq 0) { $reachable = $true; break }
        Start-Sleep -Seconds 3
    }
} finally {
    $ErrorActionPreference = $oldEap
}
if (-not $reachable) {
    throw "github.com unreachable via CONNECT proxy on 127.0.0.1:$proxyPort after 12 attempts"
}
Write-Host "OK: GitHub CONNECT proxy live and reachable on 127.0.0.1:$proxyPort"
