$ErrorActionPreference = 'Stop'

$composeFile = Join-Path $PSScriptRoot '..\docker-compose.prod.yml'
$tempDir = Join-Path ([System.IO.Path]::GetTempPath()) ("sakurafilter-compose-guard-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempDir | Out-Null

try {
    $testVariables = @{
        VCS_REF = 'test-revision'
        API_IMAGE_TAG = 'test-api'
        WEB_IMAGE_TAG = 'test-web'
        POSTGRES_DB = 'test-db'
        POSTGRES_USER = 'test-user'
        POSTGRES_PASSWORD = 'test-db-password'
        MEILI_MASTER_KEY = 'test-meili-key'
        JWT_ISSUER = 'test-issuer'
        JWT_AUDIENCE = 'test-audience'
        JWT_SIGNING_KEY = 'test-signing-key'
        ADMIN_DEV_TOKEN = 'test-admin-token'
        MINIO_ROOT_USER = 'test-minio-user'
        MINIO_ROOT_PASSWORD = 'test-minio-password'
        INITIAL_ADMIN_PASSWORD = 'test-initial-admin'
        INITIAL_OPERATOR_PASSWORD = 'test-initial-operator'
    }
    $environmentNames = @($testVariables.Keys) + 'GRAFANA_PASSWORD'
    $originalEnvironment = @{}
    foreach ($name in $environmentNames) {
        $originalEnvironment[$name] = [pscustomobject]@{
            Exists = Test-Path -LiteralPath "Env:$name"
            Value = [Environment]::GetEnvironmentVariable($name, 'Process')
        }
    }

    $compose = Get-Content -LiteralPath $composeFile -Raw
    $baseFile = Join-Path $tempDir 'compose.yml'
    Set-Content -LiteralPath $baseFile -Value $compose -NoNewline
    foreach ($name in $testVariables.Keys) { Set-Item -Path "Env:$name" -Value $testVariables[$name] }
    Remove-Item Env:GRAFANA_PASSWORD -ErrorAction SilentlyContinue
    $base = docker compose -f $baseFile config --quiet 2>&1
    if ($LASTEXITCODE -eq 0) { throw 'Compose unexpectedly accepted missing GRAFANA_PASSWORD.' }
    if (($base | Out-String) -notmatch 'GRAFANA_PASSWORD is required') {
        throw "Compose failed for an unexpected reason when GRAFANA_PASSWORD was missing: $base"
    }

    $envFile = Join-Path $tempDir 'test.env'
    Set-Content -LiteralPath $envFile -Value 'GRAFANA_PASSWORD=isolated-test-secret-8392'
    $withSecret = docker compose --env-file $envFile -f $baseFile config --quiet 2>&1
    if ($LASTEXITCODE -ne 0) { throw "Compose rejected supplied test secret: $withSecret" }

    Write-Output 'PASS: production Compose rejects missing Grafana password and accepts an explicit isolated test value.'
}
finally {
    foreach ($name in $environmentNames) {
        $original = $originalEnvironment[$name]
        if ($original.Exists) {
            Set-Item -Path "Env:$name" -Value $original.Value
        }
        else {
            Remove-Item -Path "Env:$name" -ErrorAction SilentlyContinue
        }
    }
    if (Test-Path -LiteralPath $tempDir) {
        Remove-Item -LiteralPath $tempDir -Recurse -Force
    }
}
