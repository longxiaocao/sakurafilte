# 确保自托管 runner 可稳定访问 github.com（供 checkout 前调用）
#
# WHY 需要多候选: 本机到 github.com:443 的连通性**因出口而异**, 且随时间波动。
#   直连常被阻断 (实测所有 GitHub 官方 IP 均 21s 超时), 而本机存在多个可用出口:
#     ① 系统代理 (WinINET / v2rayN xray, 实测 127.0.0.1:10808) —— 原始 CONNECT
#        握手返回 "HTTP/1.1 200 Connection established", git / api 均实测可用;
#     ② 仓库自带的 CONNECT 代理 (127.0.0.1:18924, scripts/github-connect-proxy.py)
#        —— 设计用途是 DNS 污染兜底 (ADR #52);
#     ③ 直连 —— 客户切换网络后可能恢复 (ADR #52 实测 0.46s 即 200)。
#   单一探测结果无法代表后续数分钟的链路状态, 因此按「候选级联 + 逐个预热」选路:
#   谁先通过预热就用谁, 全部失败才降级到下一个候选。
#
# 约束 (沿用 ADR #52): 代理仅对 github.com 及其子域生效, 用
#   http.https://github.com/.proxy 这一个 host-scoped key, 不污染其他域名。

$ErrorActionPreference = 'Stop'
$repoProxyPort = 18924
$taskName = 'SakuraGithubConnectProxy'
$proxyScript = 'F:/sakurafilter-real/scripts/github-connect-proxy.py'
$probeUrl = 'https://github.com/longxiaocao/sakurafilte.git'

# 预热: 在 checkout 之前用同一套 git 配置反复探测, 成功才放行。
# WHY 用 ls-remote 而不是别的探测: 它与 checkout 的 fetch 走同一个传输层
#   (同一 host、同一份 git config), 预热通过即等价于「fetch 会拿到同样的链路」。
# 退避: 5s * 尝试次数, 上限 30s。
function Invoke-Warmup {
    param([int]$Attempts = 6, [string]$Label = 'warmup', [string]$ProxyUrl = '')
    $oldEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        for ($i = 1; $i -le $Attempts; $i++) {
            if ($ProxyUrl) {
                & git -c "http.https://github.com/.proxy=$ProxyUrl" ls-remote $probeUrl HEAD 2>$null | Out-Null
            } else {
                & git ls-remote $probeUrl HEAD 2>$null | Out-Null
            }
            if ($LASTEXITCODE -eq 0) {
                Write-Host "OK: GitHub $Label succeeded (attempt $i of $Attempts)"
                return $true
            }
            if ($i -lt $Attempts) {
                $wait = [Math]::Min(30, 5 * $i)
                Write-Host "$Label attempt $i failed; retrying in ${wait}s"
                Start-Sleep -Seconds $wait
            }
        }
    } finally {
        $ErrorActionPreference = $oldEap
    }
    Write-Host "::error::GitHub $Label failed after $Attempts attempts; checkout would fail and (as a required check) block the branch."
    return $false
}

# 候选收集: 系统代理 → 仓库自带代理 → 直连。
function Get-ProxyCandidates {
    $result = @()

    # ① 系统代理 (Windows WinINET)。v2rayN 等客户端在此登记本地 HTTP 代理。
    try {
        $inet = Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Internet Settings' -ErrorAction SilentlyContinue
        if ($inet -and $inet.ProxyEnable -eq 1 -and $inet.ProxyServer) {
            $addr = $null
            foreach ($entry in ($inet.ProxyServer -split ';')) {
                $kv = $entry -split '=', 2
                if ($kv.Count -eq 2) {
                    # 形如 http=host:port;https=host:port —— 优先 https
                    if ($kv[0].Trim().ToLower() -eq 'https' -or $kv[0].Trim().ToLower() -eq 'http') {
                        $addr = $kv[1].Trim(); break
                    }
                } elseif ($entry -notmatch '=' -and $entry.Trim()) {
                    $addr = $entry.Trim(); break
                }
            }
            if ($addr) {
                if ($addr -notmatch '://') { $addr = "http://$addr" }
                $result += @{ Name = '系统代理 (WinINET)'; Url = $addr }
            }
        }
    } catch {
        Write-Host "system proxy lookup failed: $($_.Exception.Message)"
    }

    # ② 环境变量代理
    foreach ($v in 'HTTPS_PROXY', 'https_proxy', 'HTTP_PROXY', 'http_proxy') {
        $val = [Environment]::GetEnvironmentVariable($v)
        if ($val) {
            $result += @{ Name = "环境变量 $v"; Url = $val }
            break
        }
    }

    # ③ 仓库自带 CONNECT 代理 (仅在端口确实在监听时才作为候选)
    if (Get-NetTCPConnection -LocalPort $repoProxyPort -State Listen -ErrorAction SilentlyContinue) {
        $result += @{ Name = '仓库 CONNECT 代理'; Url = "http://127.0.0.1:$repoProxyPort" }
    }

    return $result
}

# 确保仓库自带代理进程存活。WHY 不是「无条件清理残留实例再重启」: 多个
#   self-hosted job 可能并发执行本脚本, 无条件 kill 会造成端口窗口期无人监听,
#   正在跑的其它 job 的请求全部被拒 (实测 2026-12-30 代理被重启时
#   127.0.0.1:18924 connection refused, 正在跑的 API 请求全部失败)。
#   正确策略: 先探测健康性, 只有「未监听」或「在监听但不健康」才清理并重启。
function Test-RepoProxyHealth {
    $oldEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        & git -c "http.https://github.com/.proxy=http://127.0.0.1:$repoProxyPort" ls-remote $probeUrl HEAD 2>$null | Out-Null
        return ($LASTEXITCODE -eq 0)
    } finally {
        $ErrorActionPreference = $oldEap
    }
}

function Start-RepoProxyFresh {
    # 清理占用端口的残留实例后重启计划任务。
    # WHY 必须清: 代理脚本已去掉 SO_REUSEADDR (端口独占), 残留实例会让新实例
    #   bind 失败并退出码 2 —— 端口看似在监听, 实则无人服务。
    $orphans = Get-CimInstance Win32_Process -Filter "Name = 'python.exe'" -ErrorAction SilentlyContinue |
        Where-Object { $_.CommandLine -like '*github-connect-proxy*' }
    foreach ($p in $orphans) {
        Write-Host "killing stale proxy process PID $($p.ProcessId)"
        Stop-Process -Id $p.ProcessId -Force -ErrorAction SilentlyContinue
    }
    if ($orphans) { Start-Sleep -Seconds 1 }

    $existing = Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
    if ($null -eq $existing) {
        # 首次部署: 注册计划任务（登录时启动，常驻）
        $py = (Get-Command python -ErrorAction Stop).Source
        $action = New-ScheduledTaskAction -Execute $py -Argument "`"$proxyScript`""
        $user = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
        $trigger = New-ScheduledTaskTrigger -AtLogOn -User $user
        $settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Seconds 0) -RestartCount 10 -RestartInterval (New-TimeSpan -Seconds 30)
        Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger -Settings $settings -RunLevel Limited -Force | Out-Null
        Write-Host "registered scheduled task $taskName"
    }
    Start-ScheduledTask -TaskName $taskName
    for ($i = 0; $i -lt 30; $i++) {
        if (Get-NetTCPConnection -LocalPort $repoProxyPort -State Listen -ErrorAction SilentlyContinue) { break }
        Start-Sleep -Seconds 1
    }
}

# 0. 仓库自带代理: 仅在「未监听」或「在监听但不健康」时才重启, 健康则复用。
if (Get-NetTCPConnection -LocalPort $repoProxyPort -State Listen -ErrorAction SilentlyContinue) {
    if (Test-RepoProxyHealth) {
        Write-Host "OK: repo CONNECT proxy healthy on 127.0.0.1:$repoProxyPort; reusing"
    } else {
        Write-Host "repo proxy is listening but unhealthy; restarting it"
        Start-RepoProxyFresh
    }
} else {
    Write-Host "repo proxy is not listening; starting it"
    Start-RepoProxyFresh
}

# 1. 候选级联选路: 逐个预热, 谁先通过用谁。
$candidates = Get-ProxyCandidates
Write-Host "proxy candidates: $(($candidates | ForEach-Object { "$($_.Name)=$($_.Url)" }) -join ' | ')"
foreach ($c in $candidates) {
    Write-Host "trying $($c.Name) -> $($c.Url)"
    if (Invoke-Warmup -Attempts 6 -Label "$($c.Name) warmup" -ProxyUrl $c.Url) {
        & git config --global http.https://github.com/.proxy $c.Url
        Write-Host "OK: using $($c.Name) ($($c.Url)) for github.com"
        exit 0
    }
}

# 2. 所有代理候选都不可用 -> 直连兜底 (客户切换网络后直连可能恢复)。
Write-Host "all proxy candidates failed; falling back to direct connection"
& git config --global --unset http.https://github.com/.proxy 2>$null | Out-Null
if (Invoke-Warmup -Attempts 8 -Label 'direct warmup') {
    Write-Host "OK: using direct connection for github.com"
    exit 0
}

# 3. 直连也不可用 -> 明确失败。此时让 job 停在带诊断信息的一步,
#   而不是让 checkout 以「21s 连接超时」这种无诊断价值的方式失败。
throw "github.com unreachable via all proxy candidates and direct connection"
