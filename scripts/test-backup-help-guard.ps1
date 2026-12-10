$ErrorActionPreference = 'Stop'

# 守卫: backup-db.sh 的 --help 必须零副作用 (2026-12-10 回归)。
# 原实现忽略未知参数, `bash backup-db.sh --help` 会真的跑一次生产 pg_dump。
# 这里只做静态源码断言 (跨平台可靠); --help 的实际无副作用行为由人工/CI bash 环境验证。
$root = $PSScriptRoot
if (-not $root) { $root = Join-Path (Get-Location).Path 'scripts' }
$lines = Get-Content -LiteralPath (Join-Path $root 'backup-db.sh') -Encoding UTF8

$helpLine = -1
$execLine = -1
for ($i = 0; $i -lt $lines.Count; $i++) {
    $line = $lines[$i]
    if ($line.Contains('print_help; exit 0')) { $helpLine = $i }
    if ($line -match '^\s*docker\s' -and $line -match 'pg_dump') { $execLine = $i }
}

if ($helpLine -lt 0) { throw 'Missing -h/--help -> print_help; exit 0 branch.' }
if ($execLine -lt 0) { throw 'Cannot locate pg_dump execution line; review script manually.' }
if ($helpLine -ge $execLine) {
    throw "Help branch (line $($helpLine+1)) must precede pg_dump execution (line $($execLine+1))."
}

Write-Host 'backup-db.sh --help guard (static): PASS'
