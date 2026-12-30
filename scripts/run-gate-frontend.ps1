# Gate Vite 5176 for self-hosted perf/Audit runner.
# Hosted by Task Scheduler so it survives runner job cleanup and IDE session exit.
$ErrorActionPreference = 'Stop'
$RepoRoot = Split-Path $PSScriptRoot -Parent
$env:SAKURA_API_PROXY_TARGET = 'http://localhost:5148'
Set-Location (Join-Path $RepoRoot 'frontend')
# WHY port 5176 (ADR #82): 5175 belongs to local `npm run dev` (vite.config.ts,
#   AGENTS.md), while 5176 is exclusively owned by this gate stack. Separating
#   the ports removes the dev-vs-gate contention that ADR #74 only mitigated with
#   a specific bind (127.0.0.1) and an identity probe.
#   --host 127.0.0.1 keeps the gate loopback-only, matching every consumer
#   (CI workflow, ensure-perf-stack) at http://localhost:5176.
& npx vite --port 5176 --host 127.0.0.1
