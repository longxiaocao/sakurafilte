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

$env:PG_TEST_CONNECTION_STRING = $ConnectionString

Write-Host '[1/2] 运行 API PostgreSQL 集成测试...' -ForegroundColor Cyan
dotnet test backend/tests/SakuraFilter.Api.Tests/SakuraFilter.Api.Tests.csproj `
    --filter 'Category=Integration' --logger 'console;verbosity=minimal'
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host '[2/2] 运行 ETL 集成测试...' -ForegroundColor Cyan
dotnet test backend/tests/SakuraFilter.Etl.Tests/SakuraFilter.Etl.Tests.csproj `
    --filter 'Category=Integration' --logger 'console;verbosity=minimal'
exit $LASTEXITCODE
