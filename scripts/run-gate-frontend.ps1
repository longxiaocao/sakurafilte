# Gate Vite 5175 for self-hosted perf/Audit runner.
# Hosted by Task Scheduler so it survives runner job cleanup and IDE session exit.
$ErrorActionPreference = 'Stop'
$RepoRoot = Split-Path $PSScriptRoot -Parent
$env:SAKURA_API_PROXY_TARGET = 'http://localhost:5148'
Set-Location (Join-Path $RepoRoot 'frontend')
# WHY --host 127.0.0.1 (not 0.0.0.0): port 5175 is BOTH the documented local dev
#   port (vite.config.ts server.port, AGENTS.md) and this gate port. On Windows a
#   later `vite` bound to 127.0.0.1:5175 SUCCEEDS even while this gate holds
#   0.0.0.0:5175 (a specific bind wins over a wildcard for `localhost`), so the
#   audit silently talks to an unrelated backend. Observed 2026-12-30: a leftover
#   dev server proxied to the E2E stack (55148), whose catalog is empty and whose
#   admin password differs -> 19 admin routes bounced to /login and the audit
#   failed for 10 minutes with a misleading diff.
#   Holding the SPECIFIC loopback address makes a later dev-server bind fail, so
#   vite falls back to the next free port instead of silently hijacking the gate.
#   Everything that consumes the gate (CI workflow, ensure-perf-stack) talks to
#   http://localhost:5175, i.e. loopback only -- 0.0.0.0 is not needed.
& npx vite --port 5175 --host 127.0.0.1
