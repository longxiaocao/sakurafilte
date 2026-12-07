param(
    [string]$ContainerName = 'sakurafilter-restore-api-go-20261130',
    [int]$MaxApiElapsedMs = 500,
    [int]$Repetitions = 3
)

$ErrorActionPreference = 'Stop'

if ($ContainerName -notmatch '^sakurafilter-restore-api-go-') {
    throw '该验收脚本仅允许访问隔离恢复演练 API 容器。'
}
if ($MaxApiElapsedMs -lt 1 -or $Repetitions -lt 1) {
    throw 'MaxApiElapsedMs 和 Repetitions 必须为正数。'
}

$image = docker inspect $ContainerName --format '{{.Config.Image}}'
if ($LASTEXITCODE -ne 0 -or $image -notmatch '^sakurafilter-api:candidate-go-') {
    throw '目标容器不存在，或其镜像不是隔离候选 API；停止测试。'
}

$groups = @(
    @{ Name = '4448401'; Queries = @('4448401', '444-8401', '444 8401') },
    @{ Name = 'SL5678'; Queries = @('SL5678', 'SL-5678', 'SL 5678') },
    @{ Name = 'broad-MANN'; Queries = @('mann', 'MANN', 'M A N N'); PageSize = 6 }
)
$failures = [System.Collections.Generic.List[string]]::new()

foreach ($group in $groups) {
    $pageSize = if ($group.ContainsKey('PageSize')) { [int]$group.PageSize } else { 1 }
    $samples = [System.Collections.Generic.List[int]]::new()
    $totals = [System.Collections.Generic.List[long]]::new()
    $hitKeys = [System.Collections.Generic.List[string]]::new()

    for ($round = 0; $round -lt $Repetitions; $round++) {
        foreach ($query in $group.Queries) {
            $body = @{ q = $query; page = 1; pageSize = $pageSize } | ConvertTo-Json -Compress
            $escapedBody = $body.Replace("'", "'\''")
            $curlCommand = "curl --max-time 15 -sS -w '`nHTTP:%{http_code}' -H 'Content-Type: application/json' --data-raw '$escapedBody' http://127.0.0.1:8080/api/public/oem-catalog/search"
            $raw = docker exec $ContainerName sh -lc $curlCommand
            if ($LASTEXITCODE -ne 0) {
                throw "隔离 API 请求失败：$query"
            }

            $responseText = $raw -join "`n"
            $statusMarker = $responseText.LastIndexOf("`nHTTP:")
            if ($statusMarker -lt 0) {
                throw "隔离 API 未返回 HTTP 状态：$query"
            }

            $status = $responseText.Substring($statusMarker + 6)
            if ($status -ne '200') {
                throw "隔离 API 返回 HTTP $status：$query"
            }

            $payload = $responseText.Substring(0, $statusMarker) | ConvertFrom-Json
            $expectedHitCount = [Math]::Min($pageSize, [long]$payload.total)
            if ($payload.hits.Count -ne $expectedHitCount) {
                throw "样本查询 $query 应返回 $expectedHitCount 条首屏命中，实际为 $($payload.hits.Count) 条。"
            }
            $totals.Add([long]$payload.total)
            $hitKeys.Add([string]$payload.hits[0].key)
            $samples.Add([int]$payload.elapsedMs)
        }
    }

    $sameHit = ($hitKeys | Select-Object -Unique).Count -eq 1
    $sameTotal = ($totals | Select-Object -Unique).Count -eq 1
    $sorted = @($samples | Sort-Object)
    $p95Index = [Math]::Max(0, [Math]::Ceiling($sorted.Count * 0.95) - 1)
    $p95 = $sorted[$p95Index]
    Write-Output ("group={0} aliasesEquivalent={1} totalConsistent={2} backendP95Ms={3}" -f $group.Name, $sameHit, $sameTotal, $p95)

    if (-not $sameHit) { $failures.Add("$($group.Name): 不同分隔符返回了不同产品") }
    if (-not $sameTotal) { $failures.Add("$($group.Name): 不同分隔符命中总数不一致") }
    if ($p95 -gt $MaxApiElapsedMs) { $failures.Add("$($group.Name): 后端 P95 $p95 ms 超过 $MaxApiElapsedMs ms") }
}

# 无全局 q 的字段筛选也要走通；同时验证 SQL 不会绑定未引用的空 @q 参数。
$brandResponse = docker exec $ContainerName sh -lc "curl --max-time 15 -sS 'http://127.0.0.1:8080/api/public/oem-catalog/typeahead?field=oem-brand&q=mann'"
if ($LASTEXITCODE -ne 0) { throw '读取隔离恢复副本的 OEM Brand 联想样本失败。' }
$brandPayload = ($brandResponse -join "`n") | ConvertFrom-Json
if ($brandPayload.count -lt 1) { throw '隔离恢复副本未提供 OEM Brand 字段筛选样本。' }
$sampleBrand = [string]$brandPayload.items[0]
$brandBody = @{ oemBrand = $sampleBrand; page = 1; pageSize = 1 } | ConvertTo-Json -Compress
$brandSamples = [System.Collections.Generic.List[int]]::new()
$brandTotals = [System.Collections.Generic.List[long]]::new()
for ($round = 0; $round -lt $Repetitions; $round++) {
    $escapedBrandBody = $brandBody.Replace("'", "'\''")
    $brandCurlCommand = "curl --max-time 15 -sS -w '`nHTTP:%{http_code}' -H 'Content-Type: application/json' --data-raw '$escapedBrandBody' http://127.0.0.1:8080/api/public/oem-catalog/search"
    $brandRaw = docker exec $ContainerName sh -lc $brandCurlCommand
    if ($LASTEXITCODE -ne 0) { throw 'OEM Brand 字段筛选请求失败。' }
    $brandText = $brandRaw -join "`n"
    $brandMarker = $brandText.LastIndexOf("`nHTTP:")
    if ($brandMarker -lt 0 -or $brandText.Substring($brandMarker + 6) -ne '200') {
        throw 'OEM Brand 字段筛选未返回 HTTP 200。'
    }
    $brandResult = $brandText.Substring(0, $brandMarker) | ConvertFrom-Json
    if ($brandResult.hits.Count -ne 1) { throw 'OEM Brand 字段筛选未返回预期首屏结果。' }
    $brandSamples.Add([int]$brandResult.elapsedMs)
    $brandTotals.Add([long]$brandResult.total)
}
$brandP95Index = [Math]::Max(0, [Math]::Ceiling($brandSamples.Count * 0.95) - 1)
$brandP95 = @($brandSamples | Sort-Object)[$brandP95Index]
$brandTotalConsistent = ($brandTotals | Select-Object -Unique).Count -eq 1
Write-Output ("fieldOnly=oemBrand totalConsistent={0} backendP95Ms={1}" -f $brandTotalConsistent, $brandP95)
if (-not $brandTotalConsistent) { $failures.Add('OEM Brand 字段筛选重复请求的命中总数不一致') }
if ($brandP95 -gt $MaxApiElapsedMs) { $failures.Add("OEM Brand 字段筛选后端 P95 $brandP95 ms 超过 $MaxApiElapsedMs ms") }

if ($failures.Count -gt 0) {
    $failures | ForEach-Object { Write-Error $_ }
    exit 1
}

Write-Output '隔离目录搜索性能与分隔符兼容验收通过。'
