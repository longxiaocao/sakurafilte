param(
    [string]$NginxImage = "nginx:1.29-alpine",
    [string]$PythonImage = "python:3.12-slim"
)

$ErrorActionPreference = "Stop"
$testId = [Guid]::NewGuid().ToString("N").Substring(0, 12)
$network = "sf-minio-dns-$testId"
$nginx = "sf-nginx-test-$testId"
$backendA = "sf-minio-a-$testId"
$backendB = "sf-minio-b-$testId"
$tempDir = Join-Path ([System.IO.Path]::GetTempPath()) "sf-nginx-minio-$testId"
$nginxConf = Join-Path $tempDir "nginx.conf"

function Invoke-DockerText {
    param([string[]]$DockerArgs)
    $output = & docker @DockerArgs 2>&1
    if ($LASTEXITCODE -ne 0) {
        throw "docker $($DockerArgs -join ' ') failed: $output"
    }
    return ($output | Out-String).Trim()
}

function Start-MockMinio {
    param([string]$Name, [string]$Marker)
    $serverCode = "from http.server import BaseHTTPRequestHandler,HTTPServer; H=type('H',(BaseHTTPRequestHandler,),{'do_GET':lambda s:(s.send_response(200),s.end_headers(),s.wfile.write(('${Marker}:'+s.path).encode())),'do_HEAD':lambda s:(s.send_response(200),s.end_headers()),'log_message':lambda *a:None}); HTTPServer(('0.0.0.0',9000),H).serve_forever()"
    Invoke-DockerText @("run", "-d", "--name", $Name, "--network", $network, "--network-alias", "minio", $PythonImage, "python", "-u", "-c", $serverCode) | Out-Null
}

function Wait-MockMinio {
    param([string]$ExpectedMarker)

    $probeCode = "import sys, urllib.request; expected='${ExpectedMarker}:/ready'; body=urllib.request.urlopen('http://minio:9000/ready', timeout=1).read().decode(); sys.exit(0 if body == expected else 1)"
    for ($attempt = 1; $attempt -le 20; $attempt++) {
        & docker run --rm --network $network $PythonImage python -c $probeCode 2>$null | Out-Null
        if ($LASTEXITCODE -eq 0) {
            return
        }
        Start-Sleep -Milliseconds 250
    }

    throw "Mock MinIO '$ExpectedMarker' did not become ready before the proxy test."
}

try {
    New-Item -ItemType Directory -Path $tempDir -Force | Out-Null
    $config = @'
events {}
http {
    resolver 127.0.0.11 valid=1s ipv6=off;
    upstream sakura_minio {
        zone sakura_minio 64k;
        server minio:9000 resolve;
        keepalive 4;
    }
    server {
        listen 8080;
        location ^~ /media/sakurafilter/ {
            limit_except GET HEAD { deny all; }
            proxy_pass http://sakura_minio/sakurafilter/;
        }
        location /media/ { return 404; }
    }
}
'@
    Set-Content -LiteralPath $nginxConf -Value $config -Encoding ascii

    Invoke-DockerText @("network", "create", $network) | Out-Null
    Start-MockMinio -Name $backendA -Marker "backend-a"
    Wait-MockMinio -ExpectedMarker "backend-a"
    Invoke-DockerText @("run", "-d", "--name", $nginx, "--network", $network, "-p", "127.0.0.1::8080", "--volume", "${nginxConf}:/etc/nginx/nginx.conf:ro", $NginxImage) | Out-Null

    $mapped = Invoke-DockerText @("port", $nginx, "8080/tcp")
    $port = [int](($mapped -split ":")[-1])
    $baseUrl = "http://127.0.0.1:$port"

    # WHY: Docker 返回端口映射时 Nginx 进程可能仍在启动；等待代理和上游的真实响应，避免首个请求撞上启动竞态。
    $proxyReady = $false
    for ($attempt = 1; $attempt -le 20; $attempt++) {
        try {
            $readyResponse = Invoke-WebRequest "$baseUrl/media/sakurafilter/ready" -UseBasicParsing -TimeoutSec 2
            $readyBody = [System.Text.Encoding]::UTF8.GetString($readyResponse.Content)
            if ($readyResponse.StatusCode -eq 200 -and $readyBody -eq "backend-a:/sakurafilter/ready") {
                $proxyReady = $true
                break
            }
        } catch {
            # Poll until the Nginx listener and DNS-resolved upstream are both accepting requests.
        }
        Start-Sleep -Milliseconds 250
    }
    if (-not $proxyReady) { throw "Nginx proxy did not return the expected upstream readiness response." }

    $response = Invoke-WebRequest "$baseUrl/media/sakurafilter/probe.jpg" -UseBasicParsing
    $body = [System.Text.Encoding]::UTF8.GetString($response.Content)
    if ($response.StatusCode -ne 200 -or $body -ne "backend-a:/sakurafilter/probe.jpg") { throw "Initial GET returned status $($response.StatusCode) and body '$body'." }
    $head = Invoke-WebRequest "$baseUrl/media/sakurafilter/probe.jpg" -Method Head -UseBasicParsing
    if ($head.StatusCode -ne 200) { throw "HEAD was not proxied successfully." }
    try {
        Invoke-WebRequest "$baseUrl/media/sakurafilter/probe.jpg" -Method Put -Body "blocked" -UseBasicParsing | Out-Null
        throw "PUT unexpectedly passed the GET/HEAD restriction."
    } catch {
        if ($_.Exception.Message -like "*unexpectedly passed*") { throw }
        $status = [int]$_.Exception.Response.StatusCode
        if ($status -ne 403) { throw "PUT should return 403; received $status." }
    }
    try {
        Invoke-WebRequest "$baseUrl/media/other-bucket/probe.jpg" -UseBasicParsing | Out-Null
        throw "A non-product bucket path unexpectedly passed."
    } catch {
        if ($_.Exception.Message -like "*unexpectedly passed*") { throw }
        $status = [int]$_.Exception.Response.StatusCode
        if ($status -ne 404) { throw "Other bucket path should return 404; received $status." }
    }

    Invoke-DockerText @("rm", "-f", $backendA) | Out-Null
    Start-Sleep -Seconds 2
    Start-MockMinio -Name $backendB -Marker "backend-b"
    Wait-MockMinio -ExpectedMarker "backend-b"
    $response = Invoke-WebRequest "$baseUrl/media/sakurafilter/probe.jpg" -UseBasicParsing
    $body = [System.Text.Encoding]::UTF8.GetString($response.Content)
    if ($response.StatusCode -ne 200 -or $body -ne "backend-b:/sakurafilter/probe.jpg") { throw "Replacement GET returned status $($response.StatusCode) and body '$body'." }

    Write-Output "PASS: GET/HEAD, write rejection, bucket isolation, URI mapping, and Docker DNS re-resolution."
}
catch {
    foreach ($container in @($nginx, $backendA, $backendB)) {
        $logs = & docker logs $container 2>&1
        if ($LASTEXITCODE -eq 0) { Write-Error -Message "$container logs:`n$logs" -ErrorAction Continue }
    }
    throw
}
finally {
    foreach ($container in @($nginx, $backendA, $backendB)) {
        & docker rm -f $container 2>$null | Out-Null
    }
    & docker network rm $network 2>$null | Out-Null
    if (Test-Path -LiteralPath $tempDir) { Remove-Item -LiteralPath $tempDir -Recurse -Force }
}
