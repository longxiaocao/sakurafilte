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

# 预热: 在 checkout 之前用同一套 git 配置反复探测, 成功才放行。
# WHY 需要它: 单次探测通过不代表 checkout 那一刻链路仍可用 ——
#   实测 2026-12-30 (run 52695758541) 直连探测通过后, checkout 仍因 curl 28
#   (21s 无法连接 github.com:443) 失败, 而 actions/checkout 自带的重试全部耗尽。
#   该工作流的 job 名已在 required_status_checks 内, checkout 失败即锁死分支。
# WHY 用 ls-remote 而不是别的探测: 它与 checkout 的 fetch 走同一个传输层
#   (同一 host、同一份 git config, 含 http.https://github.com/.proxy),
#   预热通过即等价于「fetch 会拿到同样的链路」。
# 退避: 5s * 尝试次数, 上限 30s。
function Invoke-Warmup {
    param([int]$Attempts = 6)
    $oldEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        for ($i = 1; $i -le $Attempts; $i++) {
            & git ls-remote $probeUrl HEAD 2>$null | Out-Null
            if ($LASTEXITCODE -eq 0) {
                Write-Host "OK: GitHub warmup succeeded (attempt $i of $Attempts)"
                return $true
            }
            if ($i -lt $Attempts) {
                $wait = [Math]::Min(30, 5 * $i)
                Write-Host "warmup attempt $i failed; retrying in ${wait}s"
                Start-Sleep -Seconds $wait
            }
        }
    } finally {
        $ErrorActionPreference = $oldEap
    }
    Write-Host "::error::GitHub warmup failed after $Attempts attempts; checkout would fail and (as a required check) block the branch."
    return $false
}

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
    # 直连探测通过后仍要做带退避的预热: 探测与 checkout 之间存在时间窗,
    # 实测 (2026-12-30, run 52695758541) 直连在 checkout 时仍可能 21s 超时。
    # WHY 预热失败不 exit 0: 预热失败意味着链路此刻确实不可用, 若仍放行,
    #   checkout 必然失败 -> job 报 failure -> 分支被 required check 锁死。
    #   此时应降级到 CONNECT 代理 (该代理正是为「直连劣化」而存在)。
    if (Invoke-Warmup) { exit 0 }
    Write-Host "direct warmup failed; falling back to CONNECT proxy"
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

# WHY: 端口监听不等于健康 IP 预热完成；必须做带退避的连通性校验，避免 checkout 首个 fetch 撞上冷启动 502。
#   PowerShell 5.1 在 ErrorActionPreference=Stop 时, git 写 stderr 会直接抛出 NativeCommandError
#   中断循环, 因此校验期间临时恢复 Continue, 确保真正完成全部重试。
# WHY 复用 Invoke-Warmup: 代理路径与直连路径共用同一重试机制与退避曲线,
#   且此时 git config 里已设好 http.https://github.com/.proxy, ls-remote 走的正是
#   checkout 将要走的代理链路 —— 预热通过即等价于「fetch 会拿到同样的链路」。
#   代理场景单次连接失败率更高, 故给到 8 次尝试。
if (-not (Invoke-Warmup -Attempts 8)) {
    throw "github.com unreachable via CONNECT proxy on 127.0.0.1:$proxyPort after 8 warmup attempts"
}
Write-Host "OK: GitHub CONNECT proxy live and reachable on 127.0.0.1:$proxyPort"
