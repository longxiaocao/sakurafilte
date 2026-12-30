[CmdletBinding()]
param(
    [Parameter()]
    [string]$ConnectionString = $env:PG_TEST_CONNECTION_STRING
)

$ErrorActionPreference = 'Stop'

function Stop-Safely([string]$Message) {
    Write-Error $Message
    exit 2
}

if ([string]::IsNullOrWhiteSpace($ConnectionString)) {
    Stop-Safely '必须提供 -ConnectionString，或设置 PG_TEST_CONNECTION_STRING。该脚本不会读取生产连接配置。'
}

# WHY: 集成测试基类会 TRUNCATE CASCADE，连接串必须显式指向隔离库，防止误清空生产数据。
if ($ConnectionString -match '(?i)(^|[; ])Database=sakurafilter(;|$)') {
    Stop-Safely '安全检查失败：拒绝使用生产数据库 Database=sakurafilter。'
}
if ($ConnectionString -notmatch '(?i)(^|[; ])Database=sakurafilter_int_tests(;|$)') {
  Stop-Safely '安全检查失败：连接串必须包含 Database=sakurafilter_int_tests。'
}

# WHY: 仅校验库名不足以防假失败 —— perf 栈 PG 实例 (25432) 同时承载门禁后端与
#   压测写入，集成测试的 TRUNCATE CASCADE 会与高负载写入竞争，触发 Npgsql 默认
#   30s CommandTimeout (2026-12-30 实测 15/117 失败；同一连接串指向隔离 PG 实例
#   55432 时 117/117 全通过)。拒绝 perf 实例，强制使用独立 PG 端口。
if ($ConnectionString -match '(?i)(^|[; ])Port=25432(;|$)') {
  Stop-Safely '安全检查失败：拒绝使用 perf 栈 PG 实例 (Port=25432)，请指向独立 PG 实例 (如 55432)。'
}

$env:PG_TEST_CONNECTION_STRING = $ConnectionString

Write-Host '[1/2] 运行 API PostgreSQL 集成测试...' -ForegroundColor Cyan
dotnet test backend/tests/SakuraFilter.Api.Tests/SakuraFilter.Api.Tests.csproj `
    --filter 'Category=Integration' --logger 'console;verbosity=minimal'
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host '[2/2] 运行 ETL 集成测试...' -ForegroundColor Cyan
dotnet test backend/tests/SakuraFilter.Etl.Tests/SakuraFilter.Etl.Tests.csproj `
    --filter 'Category=Integration' --logger 'console;verbosity=minimal'
exit $LASTEXITCODE
