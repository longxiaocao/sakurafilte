$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$deployScript = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'deploy-prod.sh') -Raw
$migrationScript = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'migrate.sh') -Raw
$productionCompose = Get-Content -LiteralPath (Join-Path $repoRoot 'docker-compose.prod.yml') -Raw
$apiDockerfile = Get-Content -LiteralPath (Join-Path $repoRoot 'docker/Dockerfile.api') -Raw
$webDockerfile = Get-Content -LiteralPath (Join-Path $repoRoot 'docker/Dockerfile.web') -Raw
$dockerWorkflow = Get-Content -LiteralPath (Join-Path $repoRoot '.github/workflows/docker.yml') -Raw
$dockerIgnore = Get-Content -LiteralPath (Join-Path $repoRoot '.dockerignore') -Raw
$nginxConfig = Get-Content -LiteralPath (Join-Path $repoRoot 'docker/nginx.conf') -Raw
$updateCommands = [regex]::Matches($deployScript, '(?m)^dc up -d --no-deps --force-recreate\s+(?<services>[a-z0-9_ -]+?)(?:\s+\|\||$)')

if ($deployScript -match 'ALLOW_DIRTY_DEPLOY' -or
    $deployScript -notmatch '(?m)^if \[ -n "\$\(git status --porcelain\)" \]; then$') {
    throw 'Production builds must reject every dirty worktree so the OCI revision label identifies the exact source contents.'
}

if ($updateCommands.Count -ne 2) {
    throw "Expected exactly two explicit app update commands (api and web), found $($updateCommands.Count)."
}

$services = @(
    foreach ($command in $updateCommands) {
        $command.Groups['services'].Value.Trim() -split '\s+'
    }
)
$expectedServices = @('api', 'web')
$unexpected = @($services | Where-Object { $_ -notin $expectedServices })
$missing = @($expectedServices | Where-Object { $_ -notin $services })

if ($services.Count -ne $expectedServices.Count -or $unexpected.Count -gt 0 -or $missing.Count -gt 0) {
    throw "Production app deployment must update api and web only; actual services: $($services -join ', '); unexpected: $($unexpected -join ', '); missing: $($missing -join ', ')"
}

if ($dockerIgnore -notmatch '(?m)^/?docker/certs/?$') {
    throw 'Docker build context must exclude local TLS certificates under docker/certs.'
}

if ($productionCompose -notmatch '(?s)api:\s+build:\s+context: ./backend\s+dockerfile: ../docker/Dockerfile\.api\s+args:.*?VCS_REF: \$\{VCS_REF:\?') {
    throw 'Production API build must use the canonical backend context/Dockerfile and require a VCS_REF build argument.'
}
if ($productionCompose -notmatch '(?s)web:\s+build:.*?context: \.\s+dockerfile: docker/Dockerfile\.web\s+args:.*?VCS_REF: \$\{VCS_REF:\?') {
    throw 'Production Web build must use the canonical repository-root context/Dockerfile and require a VCS_REF build argument.'
}
if ($apiDockerfile -notmatch '(?m)^ARG VCS_REF$' -or
    $apiDockerfile -notmatch '(?m)^LABEL org\.opencontainers\.image\.revision="\$\{VCS_REF\}"$' -or
    $webDockerfile -notmatch '(?m)^ARG VCS_REF$' -or
    $webDockerfile -notmatch '(?m)^LABEL org\.opencontainers\.image\.revision="\$\{VCS_REF\}"$') {
    throw 'API and Web Dockerfiles must persist the supplied source revision as the OCI revision label.'
}
if ($dockerWorkflow -notmatch '(?s)context: ./backend\s+file: ./docker/Dockerfile\.api.*?VCS_REF=\$\{\{ github\.sha \}\}' -or
    $dockerWorkflow -notmatch '(?s)context: \.\s+file: ./docker/Dockerfile\.web.*?VCS_REF=\$\{\{ github\.sha \}\}') {
    throw 'CI must build both images from the production Dockerfiles and contexts, passing the checked-out GitHub revision.'
}
if ($deployScript -notmatch '(?m)^VCS_REF=\$\(git rev-parse HEAD\)$' -or
    $deployScript -notmatch '(?m)^export VCS_REF$') {
    throw 'Production deploy must pass the exact post-pull Git revision into Compose builds.'
}
if ($deployScript -notmatch '(?s)REMOTE_REF=\$\(git rev-parse FETCH_HEAD 2>/dev/null\).*?git pull --ff-only origin "\$DEPLOY_BRANCH".*?if \[ "\$\(git rev-parse HEAD\)" != "\$REMOTE_REF" \]; then.*?exit 1') {
    throw 'Production deploy must fail closed unless HEAD exactly matches the fetched origin deployment branch; fast-forward pull alone permits publishing a clean local-only commit.'
}

$buildImagesIndex = $deployScript.IndexOf('dc build api web')
$apiRevisionGateIndex = $deployScript.IndexOf('verify_image_revision api')
$webRevisionGateIndex = $deployScript.IndexOf('verify_image_revision web')
$stopApiIndex = $deployScript.IndexOf('dc stop api')
$migrationIndex = $deployScript.IndexOf('bash scripts/migrate.sh')
if ($buildImagesIndex -lt 0 -or $apiRevisionGateIndex -lt $buildImagesIndex -or
    $webRevisionGateIndex -lt $buildImagesIndex -or
    $stopApiIndex -lt $apiRevisionGateIndex -or $stopApiIndex -lt $webRevisionGateIndex -or
    $migrationIndex -lt $apiRevisionGateIndex -or $migrationIndex -lt $webRevisionGateIndex) {
    throw 'Both app images must be built and revision-verified before stopping the API or applying migrations.'
}
if ($deployScript -notmatch '(?m)^verify_image_revision\(\)\s*\{' -or
    -not $deployScript.Contains('org.opencontainers.image.revision') -or
    $deployScript -notmatch '\[ "\$image_revision" != "\$VCS_REF" \]' -or
    -not $deployScript.Contains('verify_image_revision api "$API_IMAGE_REF"') -or
    -not $deployScript.Contains('verify_image_revision web "$WEB_IMAGE_REF"')) {
    throw 'Deployment must compare both built image OCI revisions to VCS_REF and fail closed on mismatch.'
}
if ($deployScript -notmatch '(?m)^dc up -d --no-deps --force-recreate api\b' -or
    $deployScript -notmatch '(?m)^dc up -d --no-deps --force-recreate web\b') {
    throw 'After pre-building and validating both images, deployment must start them without an implicit rebuild.'
}

$schemaGateBranch = [regex]::Match(
    $deployScript,
    '(?s)if \[ -n "\$PS_BIN" \]; then.*?\nelse(?<fallback>.*?)\nfi'
)
if (-not $schemaGateBranch.Success -or
    $schemaGateBranch.Groups['fallback'].Value -notmatch '\[FAIL\]' -or
    $schemaGateBranch.Groups['fallback'].Value -notmatch '(?m)^\s*exit 1\s*$') {
    throw 'Production deployment must fail closed when neither pwsh nor powershell is available; schema validation cannot be skipped.'
}

$networkVariableIndex = $deployScript.IndexOf('PROD_NETWORK=sakura-prod_sakura-net')
$networkCheckIndex = $deployScript.IndexOf('docker network inspect "$PROD_NETWORK"')
$composePreflightIndex = $deployScript.IndexOf('dc config --quiet')
$backupStepIndex = $deployScript.IndexOf('echo "[2/9] 数据库备份')
if ($networkVariableIndex -lt 0 -or $networkCheckIndex -lt $networkVariableIndex -or
    $backupStepIndex -lt 0 -or $networkCheckIndex -gt $backupStepIndex) {
    throw 'Production network must be validated before database backup or any deployment mutation.'
}
if ($composePreflightIndex -lt 0 -or $backupStepIndex -lt 0 -or $composePreflightIndex -gt $backupStepIndex) {
    throw 'Production Compose configuration must be validated before the backup step so missing required settings fail without starting backup work.'
}

if ($deployScript -notmatch 'MIGRATION_NETWORK="\$PROD_NETWORK"\s+bash scripts/migrate\.sh' -or
    $migrationScript -match "docker network ls .*grep '_sakura-net\$'.*head -1") {
    throw 'The verified production network must be passed explicitly to migrations; dynamic first-match network selection is unsafe.'
}

if ($migrationScript -notmatch 'docker network inspect "\$NET_NAME"' -or
    $migrationScript -notmatch 'NETWORK_ALIASES=\$\(docker inspect --format' -or
    $migrationScript -notmatch "grep -Fxq 'postgres'") {
    throw 'Migration must fail closed unless the explicit network exists and the selected PostgreSQL container is attached with the postgres DNS alias.'
}

$migrationFiles = @(Get-ChildItem -LiteralPath (Join-Path $repoRoot 'backend/migrations') -Filter '*.sql' | Sort-Object Name)
$migrationEntries = @(
    foreach ($file in $migrationFiles) {
        if ($file.Name -notmatch '^(?<number>\d{3})_.+\.sql$') {
            throw "Migration filename must start with a unique three-digit number: $($file.Name)"
        }
        [pscustomobject]@{ Number = $Matches.number; Name = $file.Name }
    }
)
$duplicateNumbers = @($migrationEntries | Group-Object Number | Where-Object Count -gt 1)
if ($duplicateNumbers.Count -gt 0) {
    throw "Migration numbers must be globally unique: $(($duplicateNumbers.Name) -join ', ')"
}

$expectedOemOrder = @(
    '031_oem_no1_clean.sql',
    '032_oem_mr1_review_mapping.sql',
    '033_oem_anchor_catalog.sql',
    '034_oem_mr1_mapping.sql',
    '049_sync_oem_brand_dictionary.sql',
    '050_oem_catalog_search_trgm_indexes.sql',
    '051_oem_catalog_application_lookup_index.sql'
)
$previousIndex = -1
foreach ($migration in $expectedOemOrder) {
    $currentIndex = [Array]::FindIndex($migrationFiles, [Predicate[System.IO.FileInfo]]{ param($file) $file.Name -eq $migration })
    if ($currentIndex -le $previousIndex) {
        throw "OEM migration filenames must preserve the dependency order in lexical execution: $migration"
    }
    $previousIndex = $currentIndex
}
if ($migrationScript -match 'OEM_DEPENDENCY_ORDER' -or
    $migrationScript -match '031_oem_catalog_search_trgm_indexes|032_oem_catalog_application_lookup_index') {
    throw 'Production migration execution must use the same globally unique lexical order as CI and E2E.'
}

$catalogProbe = [regex]::Match(
    $deployScript,
    '(?s)PROBE_RESPONSE=\$\(curl.*?api/public/oem-catalog/search.*?\)'
)
if (-not $catalogProbe.Success -or
    $catalogProbe.Value -notmatch '(?i)-X\s+POST' -or
    $catalogProbe.Value -notmatch '(?i)Content-Type:\s*application/json' -or
    $catalogProbe.Value -notmatch '(?i)--data\s+') {
    throw 'OEM catalog business probe must use the public catalog POST endpoint with a JSON body.'
}

if ($deployScript -notmatch '(?m)^PROBE_HTTP_CODE=' -or
    $deployScript -notmatch '\[\s*"\$PROBE_HTTP_CODE"\s*=\s*"200"\s*\]' -or
    $deployScript -notmatch 'PROBE_JSON.*"hits"' -or
    $deployScript -notmatch '(?m)^\s*exit 1\s*$') {
    throw 'OEM catalog business probe must require HTTP 200 and a hits response.'
}

if ($apiDockerfile -notmatch '(?s)HEALTHCHECK.*?CMD curl --fail --silent --show-error' -or
    $deployScript -notmatch '(?m)^\s*if docker exec sakura-api curl --fail --silent --show-error http://127\.0\.0\.1:8080/health/ready') {
    throw 'Deployment readiness probe must use curl, which is installed and used by the API image healthcheck.'
}

if ($nginxConfig -notmatch 'return 308 https://\$host\$request_uri;') {
    throw 'HTTP to HTTPS redirect must preserve methods for API requests.'
}

Write-Output 'PASS: app deployment updates API/Web only and does not touch database, search, object storage, or monitoring.'
Write-Output 'PASS: production deployment fails closed when the schema-gate runtime is unavailable.'
Write-Output 'PASS: production network is validated before the backup and migration sequence.'
Write-Output 'PASS: migration receives the verified production network and validates PostgreSQL network membership.'
Write-Output 'PASS: SQL migration numbers are unique and OEM dependencies follow the same lexical order in CI, E2E, and production.'
Write-Output 'PASS: CI and production use the same API/Web build contexts and Dockerfiles with mandatory source revision metadata.'
Write-Output 'PASS: API/Web images are both revision-verified before service stop or migration and start without implicit rebuild.'
Write-Output 'PASS: OEM catalog probe uses POST JSON and requires HTTP 200 with hits.'
Write-Output 'PASS: HTTP to HTTPS redirect preserves API request methods.'
