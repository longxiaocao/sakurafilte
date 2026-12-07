$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false

function Get-ComposeConfig([string[]]$ComposeFiles) {
    $arguments = @('compose')
    foreach ($file in $ComposeFiles) {
        $arguments += @('-f', $file)
    }
    $arguments += @('config', '--format', 'json')

    $command = 'docker ' + ($arguments -join ' ') + ' 2>nul'
    $output = & cmd.exe /d /c $command
    if ($LASTEXITCODE -ne 0) {
        throw "docker compose config failed: $($output -join [Environment]::NewLine)"
    }

    return ($output -join [Environment]::NewLine) | ConvertFrom-Json
}

function Assert-LoopbackBindings([string]$Name, $Config) {
    foreach ($serviceProperty in $Config.services.PSObject.Properties) {
        foreach ($port in @($serviceProperty.Value.ports)) {
            if ($null -eq $port) {
                continue
            }

            if ($port.host_ip -ne '127.0.0.1') {
                throw "$Name service '$($serviceProperty.Name)' publishes port $($port.published) on '$($port.host_ip)'; expected 127.0.0.1."
            }
        }
    }
}

function Assert-ProductionBindings([string]$Name, $Config) {
    $webPorts = @($Config.services.web.ports | Where-Object { $null -ne $_ })
    $expectedWebPorts = @('80:80/tcp', '443:443/tcp')
    $actualWebPorts = @($webPorts | ForEach-Object { "$($_.published):$($_.target)/$($_.protocol)" })

    if ($actualWebPorts.Count -ne $expectedWebPorts.Count -or
        (@($actualWebPorts | Sort-Object) -join ',') -ne (@($expectedWebPorts | Sort-Object) -join ',')) {
        throw "$Name service 'web' must publish exactly 80:80/tcp and 443:443/tcp."
    }

    foreach ($port in $webPorts) {
        $hostIp = [string]$port.host_ip
        if ($hostIp -ne '' -and $hostIp -ne '0.0.0.0') {
            throw "$Name service 'web' must remain publicly reachable on ports 80/443; found host '$($port.host_ip)'."
        }
    }

    foreach ($monitor in @(
        [pscustomobject]@{ Service = 'grafana'; Published = '3100'; Target = '3000' },
        [pscustomobject]@{ Service = 'prometheus'; Published = '9090'; Target = '9090' }
    )) {
        $ports = @($Config.services.($monitor.Service).ports | Where-Object { $null -ne $_ })
        if ($ports.Count -ne 1 -or
            $ports[0].host_ip -ne '127.0.0.1' -or
            [string]$ports[0].published -ne $monitor.Published -or
            [string]$ports[0].target -ne $monitor.Target -or
            $ports[0].protocol -ne 'tcp') {
            throw "$Name service '$($monitor.Service)' must publish only 127.0.0.1:$($monitor.Published):$($monitor.Target)/tcp."
        }
    }

    foreach ($serviceProperty in $Config.services.PSObject.Properties) {
        if ($serviceProperty.Name -in @('web', 'grafana', 'prometheus')) {
            continue
        }

        $ports = @($serviceProperty.Value.ports | Where-Object { $null -ne $_ })
        if ($ports.Count -gt 0) {
            throw "$Name service '$($serviceProperty.Name)' must not publish host ports."
        }
    }
}

$baseConfig = Get-ComposeConfig @('docker-compose.yml')
Assert-LoopbackBindings 'development' $baseConfig

if ($null -ne $baseConfig.services.postgres.ports -and @($baseConfig.services.postgres.ports).Count -gt 0) {
    throw 'Development PostgreSQL must stay on the Compose network and must not publish host port 5432.'
}

$e2eConfig = Get-ComposeConfig @('docker-compose.yml', 'docker-compose.e2e.yml')
Assert-LoopbackBindings 'e2e' $e2eConfig

$testVariables = @{
    API_IMAGE_TAG = 'compose-policy-check'
    WEB_IMAGE_TAG = 'compose-policy-check'
    VCS_REF = 'compose-policy-check'
    POSTGRES_DB = 'compose-policy-check'
    POSTGRES_USER = 'compose-policy-check'
    POSTGRES_PASSWORD = 'compose-policy-check'
    MEILI_MASTER_KEY = 'compose-policy-check'
    JWT_ISSUER = 'compose-policy-check'
    JWT_AUDIENCE = 'compose-policy-check'
    JWT_SIGNING_KEY = 'compose-policy-check'
    ADMIN_DEV_TOKEN = 'compose-policy-check'
    MINIO_ROOT_USER = 'compose-policy-check'
    MINIO_ROOT_PASSWORD = 'compose-policy-check'
    INITIAL_ADMIN_PASSWORD = 'compose-policy-check'
    INITIAL_OPERATOR_PASSWORD = 'compose-policy-check'
    GRAFANA_PASSWORD = 'compose-policy-check'
}
$originalEnvironment = @{}
try {
    # Compose 渲染只用进程内假值，避免读取真实密钥或依赖调用者是否加载 .env.prod。
    foreach ($name in $testVariables.Keys) {
        $originalEnvironment[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
        Set-Item -Path "Env:$name" -Value $testVariables[$name]
    }
    $productionConfig = Get-ComposeConfig @('docker-compose.prod.yml')
}
finally {
    foreach ($name in $testVariables.Keys) {
        if ($null -eq $originalEnvironment[$name]) {
            Remove-Item -Path "Env:$name" -ErrorAction SilentlyContinue
        }
        else {
            Set-Item -Path "Env:$name" -Value $originalEnvironment[$name]
        }
    }
}
Assert-ProductionBindings 'production' $productionConfig

Write-Output 'PASS: development and E2E ports are loopback-only, development PostgreSQL is private, production web publishes only 80/443, monitoring is loopback-only, and other production services do not publish host ports.'
