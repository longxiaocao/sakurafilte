# Gate backend 5148 for self-hosted perf/Audit runner.
# Hosted by Task Scheduler so it survives runner job cleanup and IDE session exit.
# ASCII-only comments: Windows PowerShell 5.1 reads UTF-8 scripts as ANSI.
$ErrorActionPreference = 'Stop'
$RepoRoot = Split-Path $PSScriptRoot -Parent
$EnvFile = Join-Path $RepoRoot '.env.perf'
if (-not (Test-Path -LiteralPath $EnvFile)) { throw "missing env file: $EnvFile" }

# WHY -Encoding UTF8: PowerShell 5.1 defaults to ANSI; Chinese comments in .env.perf
# otherwise corrupt multibyte boundaries and swallow adjacent KEY=VALUE lines.
Get-Content -LiteralPath $EnvFile -Encoding UTF8 | ForEach-Object {
  $line = $_.Trim()
  if ($line -eq '' -or $line.StartsWith('#') -or -not $line.Contains('=')) { return }
  $idx = $line.IndexOf('=')
  $key = $line.Substring(0, $idx).Trim()
  $val = $line.Substring($idx + 1).Trim()
  if ($val.Length -ge 2 -and (($val.StartsWith('"') -and $val.EndsWith('"')) -or ($val.StartsWith("'") -and $val.EndsWith("'")))) {
    $val = $val.Substring(1, $val.Length - 2)
  }
  [System.Environment]::SetEnvironmentVariable($key, $val, 'Process')
}

$env:ConnectionStrings__Postgres = "Host=localhost;Port=25432;Database=spike_test_v3;Username=$env:DB_USER;Password=$env:DB_PASSWORD;Maximum Pool Size=120;Connection Idle Lifetime=60"
$env:MeiliSearch__Endpoint = 'http://localhost:27700'
$env:MeiliSearch__ApiKey = $env:MEILI_MASTER_KEY
$env:Minio__Endpoint = 'localhost:25900'
$env:Minio__AccessKey = $env:MINIO_ACCESS_KEY
$env:Minio__SecretKey = $env:MINIO_SECRET_KEY
# MinIO bucket is private: leave PublicEndpoint empty so image URLs fall back to /api/public/images proxy.
$env:Minio__PublicEndpoint = ''
$env:Storage__Provider = $env:STORAGE_PROVIDER
$env:Auth__DevStaticToken = $env:ADMIN_TOKEN
$env:Search__CursorHmacKey = $env:CURSOR_HMAC_KEY
$env:RateLimit__Enabled = 'false'
$env:Typeahead__MaxCardinality = '1000000'
$env:Cors__AllowedOrigins__0 = 'http://localhost:5176'
$env:Cors__AllowedOrigins__1 = 'http://localhost'
$env:ASPNETCORE_ENVIRONMENT = 'Production'
$env:Db__AutoMigrateOnStartup = 'false'
$env:Jwt__SigningKey = $env:JWT_SIGNING_KEY
$env:Jwt__Issuer = $env:JWT_ISSUER
$env:Jwt__Audience = $env:JWT_AUDIENCE

Set-Location (Join-Path $RepoRoot 'backend\src\SakuraFilter.Api')
& dotnet bin\Release\net8.0\SakuraFilter.Api.dll --urls http://localhost:5148
