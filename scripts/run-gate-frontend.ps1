# Gate Vite 5175 for self-hosted perf/Audit runner.
# Hosted by Task Scheduler so it survives runner job cleanup and IDE session exit.
$ErrorActionPreference = 'Stop'
$RepoRoot = Split-Path $PSScriptRoot -Parent
$env:SAKURA_API_PROXY_TARGET = 'http://localhost:5148'
Set-Location (Join-Path $RepoRoot 'frontend')
& npx vite --port 5175 --host 0.0.0.0
