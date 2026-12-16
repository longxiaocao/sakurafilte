#!/usr/bin/env bash
# SakuraFilter 生产部署脚本 (V3 2026-08-25 上线审查 v3: 构建前置 + 备份策略 + 失败硬阻断)
# 用法: 在仓库根目录执行 ./scripts/deploy-prod.sh
# 前提: 已创建 .env.prod（参考 .env.prod.example；兼容历史部署使用的 .env）
#
# 安全发布顺序 (codex v3 审核要求):
#   1. 备份 (REQUIRE_BACKUP=1 默认阻断; 应急 REQUIRE_BACKUP=0 跳过)
#   2. 构建新 API 镜像 (必须在 EF 迁移之前 — 新 C# migration 需进镜像)
#   3. 停止 API (隔离)
#   4. 迁移 (EF 用新镜像 --migrate-db + SQL; 任何失败立即退出, API 保持停止)
#   5. 迁移后结构验证 (migrate.sh 内置)
#   6. 启动 PG + API (用刚构建的新镜像)
#   7. 其余服务
#   8. 健康检查 (业务探针, 失败退出)
set -uo pipefail

cd "$(dirname "$0")/.."

echo "===== SakuraFilter 生产部署 ====="

# 1. 发布来源校验与拉取最新代码
echo "[1/9] 拉取 master 最新..."
DEPLOY_BRANCH="${DEPLOY_BRANCH:-master}"
CURRENT_BRANCH=$(git symbolic-ref --short HEAD 2>/dev/null || true)
if [ -z "$CURRENT_BRANCH" ]; then
    echo "[FAIL] 发布目录处于 detached HEAD，拒绝继续"
    exit 1
fi
if [ "$CURRENT_BRANCH" != "$DEPLOY_BRANCH" ]; then
    echo "[FAIL] 当前分支为 $CURRENT_BRANCH，目标发布分支为 $DEPLOY_BRANCH"
    echo "       如需发布其他分支，请显式设置 DEPLOY_BRANCH=<branch>"
    exit 1
fi
if [ -n "$(git status --porcelain)" ]; then
    echo "[FAIL] 工作树存在未提交改动，拒绝发布；镜像 revision 标签只表示已提交源码"
    git status --short
    exit 1
fi
git fetch origin "$DEPLOY_BRANCH" || { echo "[FAIL] git fetch 失败"; exit 1; }
REMOTE_REF=$(git rev-parse FETCH_HEAD 2>/dev/null) || { echo "[FAIL] 无法读取 origin/$DEPLOY_BRANCH 的已获取提交"; exit 1; }
git pull --ff-only origin "$DEPLOY_BRANCH" || { echo "[FAIL] git pull --ff-only 失败 (请先处理分支漂移或本地改动)"; exit 1; }
if [ "$(git rev-parse HEAD)" != "$REMOTE_REF" ]; then
    echo "[FAIL] 当前 HEAD 与已获取的 origin/$DEPLOY_BRANCH 不一致，拒绝发布本地独有或已过期提交"
    exit 1
fi
VCS_REF=$(git rev-parse HEAD)
export VCS_REF

# 2. env 检查。优先 .env.prod，兼容早期文档中的 .env，禁止混用两份不同密钥。
if [ -f .env.prod ]; then
    ENV_FILE=.env.prod
elif [ -f .env ]; then
    ENV_FILE=.env
else
    echo "[FAIL] 缺少 .env.prod（或兼容的 .env）— 请 cp .env.prod.example .env.prod 并填入真实密钥"
    exit 1
fi
echo "    使用环境文件: $ENV_FILE"

# 2026-10-21 固化: 生产 api/web 容器由 compose 项目 sakurafilter-real 创建,
#   而 postgres/meilisearch 属 sakura-prod。不带 -p 时 compose 以目录名推断项目,
#   会把 api/web 视为“非本工程”从而去重建依赖, 导致 PG/Meili 短暂停机 (已实际发生)。
#   故统一固定项目名, 且更新 api/web 时必须带 --no-deps, 绝不重建依赖容器。
COMPOSE_PROJECT_NAME="${COMPOSE_PROJECT_NAME:-sakurafilter-real}"
echo "    Compose 项目: $COMPOSE_PROJECT_NAME"
dc() { docker compose -p "$COMPOSE_PROJECT_NAME" -f docker-compose.prod.yml --env-file "$ENV_FILE" "$@"; }

# 在备份和镜像构建前解析完整生产配置；缺少必需变量时立即失败，避免先触发耗时或外部写入型备份。
echo "    校验生产 Compose 配置..."
dc config --quiet || { echo "[FAIL] 生产 Compose 配置无效或必需变量缺失 — 尚未执行备份、构建、停机或迁移"; exit 1; }

# 外部网络必须由主机初始化步骤预先创建；在备份、构建、停机或迁移前检查，缺失时安全早退。
PROD_NETWORK=sakura-prod_sakura-net
if ! docker network inspect "$PROD_NETWORK" >/dev/null 2>&1; then
    echo "[FAIL] 缺少生产外部网络: $PROD_NETWORK — 尚未执行备份、停机或数据库迁移"
    echo "       请先执行: docker network create $PROD_NETWORK"
    exit 1
fi

# 3. 备份 — REQUIRE_BACKUP=1 默认阻断 (发布前必须有可恢复备份)
#    应急: REQUIRE_BACKUP=0 跳过 (仅限明确授权的紧急发布)
echo "[2/9] 数据库备份 (--verify --upload)..."
REQUIRE_BACKUP="${REQUIRE_BACKUP:-1}"
REQUIRE_REMOTE_BACKUP="${REQUIRE_REMOTE_BACKUP:-1}"
# V3(2026-08-25) codex v5: 必须 export 传给 backup-db.sh 子进程 (否则脚本读到默认值, 异机强制失效)
export REQUIRE_REMOTE_BACKUP
if [ "$REQUIRE_BACKUP" = "1" ]; then
    if bash scripts/backup-db.sh --verify --upload; then
        echo "    [OK] 备份完成 (含对象存储副本)"
    else
        echo "[FAIL] 备份失败 — REQUIRE_BACKUP=1, 发布中止"
        echo "        应急: REQUIRE_BACKUP=0 REQUIRE_REMOTE_BACKUP=0 ./scripts/deploy-prod.sh 跳过备份 (仅限明确授权)"
        exit 1
    fi
else
    echo "    [WARN] REQUIRE_BACKUP=0 — 跳过备份 (应急模式, 请确认已手工备份)"
fi

# 4. 构建并校验 API/Web 候选镜像。revision 闸门必须在停服务或迁移前通过，
#    避免 Web 镜像缺失/标签错误直到 API 已停机后才被发现。
echo "[3/9] 构建 API/Web 镜像..."
dc build api web || { echo "[FAIL] API/Web 镜像构建失败"; exit 1; }

IMAGE_REFS=$(dc config --images) || { echo "[FAIL] 无法解析 Compose 镜像引用"; exit 1; }
API_IMAGE_REF=$(printf '%s\n' "$IMAGE_REFS" | grep -E '^sakurafilter-api:' | head -n 1 || true)
WEB_IMAGE_REF=$(printf '%s\n' "$IMAGE_REFS" | grep -E '^sakurafilter-web:' | head -n 1 || true)

verify_image_revision() {
    local service="$1"
    local image_ref="$2"
    local image_revision

    if [ -z "$image_ref" ]; then
        echo "[FAIL] 找不到 $service 的 Compose 镜像引用"
        return 1
    fi

    image_revision=$(docker image inspect --format '{{ index .Config.Labels "org.opencontainers.image.revision" }}' "$image_ref" 2>/dev/null || true)
    if [ -z "$image_revision" ] || [ "$image_revision" != "$VCS_REF" ]; then
        echo "[FAIL] $service 镜像 revision 校验失败（期望 $VCS_REF，实际 ${image_revision:-缺失}）"
        return 1
    fi

    echo "    [OK] $service 镜像 revision=$image_revision"
}

verify_image_revision api "$API_IMAGE_REF" || exit 1
verify_image_revision web "$WEB_IMAGE_REF" || exit 1

# 5. 停止 API (隔离: 迁移期间无新流量, 避免新 API 跑旧 schema)
echo "[4/9] 停止 API (迁移隔离)..."
dc stop api || { echo "[FAIL] 停止 API 失败"; exit 1; }

# 6. 迁移 (EF 用新镜像 --migrate-db + SQL, 含迁移后结构验证) — 任何失败立即退出
echo "[5/9] 应用迁移 (EF --migrate-db 新镜像 + SQL + 结构验证)..."
if MIGRATION_NETWORK="$PROD_NETWORK" bash scripts/migrate.sh; then
    echo "    [OK] 迁移完成"
else
    echo "[FAIL] 迁移失败 — API 未启动, 修复后重跑 deploy-prod.sh (迁移幂等, 可安全重试)"
    exit 1
fi

# 6.5 schema 闸门 (2026-10-03 新增; 来源 .ai/suggestions.md 2026-10-03 P1 建议)
#   迁移完成后机械校验「目录里的迁移 DDL 是否都已落地到目标库」。
#   WHY 需要独立闸门: migrate.sh 内置验证只查历史表一致性 + 4 个关键列; 本步覆盖全部
#     CREATE TABLE / ADD COLUMN, 专防「CI 全绿但生产缺表/缺列」——已发生两次:
#     ① 实体声明 machine_mr1_bindings 但迁移脚本未生成 → 端点 42P01
#     ② 合并 master 后生产缺 026-029 → cross_references.is_whitelisted 等列 42703
#   失败即不启动 API (与第 5 步同策略: 结构不完整不允许新 API 跑旧 schema)。
echo "[5.5/9] schema 闸门 (迁移登记完整性 + DDL 落地)..."
PS_BIN=""
if command -v pwsh >/dev/null 2>&1; then PS_BIN=pwsh
elif command -v powershell >/dev/null 2>&1; then PS_BIN=powershell
fi
if [ -n "$PS_BIN" ]; then
    # 库名/用户取本次实际使用的 env 文件 (兼容 .env.prod 与历史 .env)
    # fix(2026-12-16): .env.prod 为 CRLF, 去尾部 \r 传给 PowerShell schema 闸门
    PG_DB_V=$(grep -oP '^POSTGRES_DB=\K.*' "$ENV_FILE" | tr -d '"\r')
    PG_USER_V=$(grep -oP '^POSTGRES_USER=\K.*' "$ENV_FILE" | tr -d '"\r')
    if "$PS_BIN" -NoProfile -ExecutionPolicy Bypass -File scripts/preflight-schema-check.ps1 -Database "$PG_DB_V" -User "$PG_USER_V"; then
        echo "    [OK] schema 闸门通过"
    else
        echo "[FAIL] schema 闸门未通过 (存在未落地的迁移 DDL) — API 未启动, 补齐迁移后重跑"
        exit 1
    fi
else
    echo "[FAIL] 未找到 pwsh/powershell — schema 闸门是强制项，拒绝继续部署"
    echo "       请先在发布机安装 PowerShell 7 (pwsh)，再重新执行部署脚本"
    exit 1
fi

# 7. 启动 API (用刚构建的新镜像; --force-recreate 确保配置/镜像变更生效)
#    2026-10-21: 不再随 api 一起重建 postgres —— 数据库重启会造成无谓停机,
#    且 postgres 属另一 compose 项目, 由 --no-deps 保证不被牵连。
echo "[6/9] 启动 api (--no-deps --force-recreate, 新镜像)..."
dc up -d --no-deps --force-recreate api || { echo "[FAIL] 启动失败"; exit 1; }

# 8. 仅更新本 Compose 项目拥有的 Web。
#    PostgreSQL/Meili/MinIO/Prometheus/Grafana 由独立 Compose 项目和命名卷管理；
#    在本项目执行 up 会生成另一组容器/卷，可能造成数据分叉、端口冲突或部分替换，必须单独维护。
echo "[7/9] 更新 Web (使用已校验镜像)..."
dc up -d --no-deps --force-recreate web || { echo "[FAIL] Web 更新失败"; exit 1; }

# 9. 验证 max_connections + 健康检查 (业务探针, 失败退出)
echo "[8/9] 验证 max_connections..."
sleep 5
MAXCONN=$(docker exec sakura-postgres sh -c 'psql -U $POSTGRES_USER -d $POSTGRES_DB -t -A -c "SHOW max_connections;"' 2>/dev/null || echo "?")
echo "    max_connections = $MAXCONN"
if [ "$MAXCONN" != "200" ]; then
    echo "    [WARN] 期望 200, 实际 $MAXCONN — 检查 compose 是否更新"
fi

echo "[9/9] backend 健康检查 (业务探针)..."
sleep 8
READY=0
for i in 1 2 3; do
    if docker exec sakura-api curl --fail --silent --show-error http://127.0.0.1:8080/health/ready >/dev/null 2>&1; then
        echo "    [OK] /health/ready 通过"
        READY=1
        break
    fi
    sleep 5
done
if [ "$READY" != "1" ]; then
    echo "[FAIL] /health/ready 未通过 (3 次重试) — 部署失败, 请检查 api 日志"
    exit 1
fi

# 业务探针: 真实查询验证 — 正式 OEM 目录搜索端点要求 POST JSON，并断言 HTTP 200 + hits 字段
#   用已知查询 filter；空结果也算搜索成功，只要响应结构正确
PROBE_OK=0
PROBE_RESPONSE=$(curl -sk -m 15 -X POST \
    -H 'Content-Type: application/json' \
    --data '{"q":"filter","page":1,"pageSize":1}' \
    -w $'\n%{http_code}' \
    "https://localhost/api/public/oem-catalog/search" 2>/dev/null || true)
PROBE_HTTP_CODE="${PROBE_RESPONSE##*$'\n'}"
PROBE_JSON="${PROBE_RESPONSE%$'\n'*}"
if [ "$PROBE_HTTP_CODE" = "200" ] && echo "$PROBE_JSON" | grep -q '"hits"'; then
    echo "    [OK] 业务探针: /api/public/oem-catalog/search 返回 JSON (含 hits)"
    PROBE_OK=1
else
    echo "    [FAIL] 业务探针: OEM 目录搜索 HTTP $PROBE_HTTP_CODE 或响应缺少 hits: $(echo "$PROBE_JSON" | head -c 120)" >&2
    exit 1
fi
if [ "$PROBE_OK" = "1" ]; then
    echo "    [OK] 业务探针通过"
fi

echo "===== 部署完成 ====="
# 2026-12-09: 调度与异机备份已落地, 不再输出"请配置"的过时提示。
echo "备份: 每日 03:00 Windows 计划任务 SakuraFilter-Daily-DB-Backup + 03:20 常驻容器 sakura-backup-cron,"
echo "      两源错开且由 backup-db.sh 当日锁去重; 手工验证: bash scripts/backup-db.sh --verify --upload --force"
echo "异机副本: R2 sakurafilter-images-prod/db-backups/ (BACKUP_S3_* 已在 .env.prod 配置, REQUIRE_REMOTE_BACKUP=1 强制)。"
echo "远端清理: 03:20 cron 源附带 --cleanup-remote --cleanup-apply, 保留 30 天/至少 3 个 (REMOTE_KEEP_DAYS/MIN_REMOTE_KEEP 可调)。"
