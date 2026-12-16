#!/usr/bin/env bash
# =============================================================
# 生产迁移执行器 (SQL + EF Core) (V3 2026-08-25 上线审查: 修复"迁移无自动应用通道")
#
# 背景: db-init/db-migrate compose 服务已禁用 (8/22 有意, 防重建清库),
#       新增迁移只能手工应用, 易漏跑.
# 通道:
#   1) SQL 迁移: backend/migrations/*.sql, 用 __sakura_migrations 表对比目录 vs 已应用
#      (表名/列名与 backend/migrations/run-migrations.sh 及生产库严格一致: basename PK + applied_at)
#   2) EF Core C# 迁移: __EFMigrationsHistory 由 EF 管理, 用 API 镜像 --migrate-db 模式执行
#      (与 compose db-init 服务等价: MigrateAsync 只跑 pending, 幂等)
# 顺序: EF 先 → SQL 后 (与 db-init/db-migrate 原编排一致)
#
# 用法:
#   bash scripts/migrate.sh --baseline --confirm  # 首次: 标记现有 SQL 迁移已应用 (需确认+结构校验)
#   MIGRATION_NETWORK=<已验证网络名> bash scripts/migrate.sh # 应用全部未应用迁移 (EF + SQL)
#   bash scripts/migrate.sh --list                # 仅列出未应用迁移, 不执行
#
# 前置: postgres 容器运行中; 需要 PG 用户/库 (默认读 .env.prod)
# =============================================================
set -euo pipefail

cd "$(dirname "$0")/.."

# --- 读取连接信息 ---
ENV_FILE=".env.prod"
if [ -f "$ENV_FILE" ]; then
    # fix(2026-12-16): .env.prod 为 CRLF, 必须去掉尾部 \r, 否则容器里 psql 找不到 "postgres\r" 角色
    PG_USER=$(grep -oP '^POSTGRES_USER=\K.*' "$ENV_FILE" | tr -d '"\r')
    PG_DB=$(grep -oP '^POSTGRES_DB=\K.*' "$ENV_FILE" | tr -d '"\r')
    PG_PASS=$(grep -oP '^POSTGRES_PASSWORD=\K.*' "$ENV_FILE" | tr -d '"\r')
    # 2026-10-03: 镜像 tag 改为不可变标识后, docker-compose.prod.yml 里是 ${API_IMAGE_TAG} 变量,
    #   无法再用 grep 直接解析字面量 tag → 改为从 env 文件读取同一变量 (单一来源)。
    API_IMAGE_TAG=$(grep -oP '^API_IMAGE_TAG=\K.*' "$ENV_FILE" | tr -d '"\r' || true)
else
    PG_USER="${PG_USER:-sakura}"
    PG_DB="${PG_DB:-sakurafilter}"
    PG_PASS="${PG_PASSWORD:-}"
fi
PG_CONTAINER="${PG_CONTAINER:-sakura-postgres}"
MIGRATIONS_DIR="backend/migrations"

MODE="${1:-apply}"
if [ "${1:-}" = "--baseline" ]; then MODE="baseline"; fi
if [ "${1:-}" = "--list" ]; then MODE="list"; fi
# --baseline 是高风险人工操作: 必须显式 --confirm, 否则拒绝执行
if [ "$MODE" = "baseline" ] && [ "${2:-}" != "--confirm" ]; then
    echo "❌ --baseline 会把当前所有 SQL 迁移标记为已应用 (不校验结构), 高风险人工操作 — 必须追加 --confirm" >&2
    exit 1
fi

if ! docker ps --format '{{.Names}}' | grep -q "^${PG_CONTAINER}$"; then
    echo "❌ postgres 容器 ${PG_CONTAINER} 未运行 — 请先 docker compose up -d postgres" >&2
    exit 1
fi

if ! docker ps --format '{{.Names}}' | grep -q "^${PG_CONTAINER}$"; then
    echo "❌ postgres 容器 ${PG_CONTAINER} 未运行 — 请先 docker compose up -d postgres" >&2
    exit 1
fi

psql() { docker exec -i "$PG_CONTAINER" psql -U "$PG_USER" -d "$PG_DB" "$@"; }

# --- 0. EF Core C# 迁移 (先于 SQL, 与 db-init/db-migrate 原编排一致) ---
#   __EFMigrationsHistory 由 EF 管理; 用 API 镜像 --migrate-db 模式执行 (MigrateAsync 幂等, 只跑 pending)
#   apply 模式才执行; list 模式只提示
if [ "$MODE" = "apply" ]; then
    echo "==> [1/2] EF Core C# 迁移 (--migrate-db)..."
    API_IMAGE="${API_IMAGE_TAG:+sakurafilter-api:${API_IMAGE_TAG}}"
    # 必须复用部署脚本已验证的网络；主机可能同时存在多个候选/E2E 网络，不能按首个匹配项猜测。
    NET_NAME="${MIGRATION_NETWORK:-}"
    if [ -z "$NET_NAME" ]; then
        echo "❌ 未指定 MIGRATION_NETWORK — 拒绝猜测网络并连接错误数据库" >&2
        echo "   生产部署应通过 deploy-prod.sh 传入已验证的生产网络" >&2
        exit 1
    fi
    if ! docker network inspect "$NET_NAME" >/dev/null 2>&1; then
        echo "❌ 迁移网络不存在: $NET_NAME — 已中止" >&2
        exit 1
    fi
    NETWORK_ALIASES=$(docker inspect --format "{{with index .NetworkSettings.Networks \"$NET_NAME\"}}{{range .Aliases}}{{println .}}{{end}}{{end}}" "$PG_CONTAINER" 2>/dev/null || true)
    if ! printf '%s\n' "$NETWORK_ALIASES" | grep -Fxq 'postgres'; then
        echo "❌ PostgreSQL 容器 $PG_CONTAINER 未在网络 $NET_NAME 上提供 postgres 别名 — 已中止" >&2
        exit 1
    fi
    # V3(2026-08-25) codex v3: EF 条件不满足必须 exit 1, 不允许降级继续 —
    #   "EF 未执行 + SQL 成功 + 返回成功" 会让新 API 在旧 schema 上启动.
    #   应急绕行: SKIP_EF=1 (仅限明确授权, 且确认无 pending EF 迁移)
    if [ "${SKIP_EF:-0}" = "1" ]; then
        echo "⚠️ SKIP_EF=1 — 跳过 EF 迁移 (应急, 请确认无 pending C# migration)"
    elif [ -n "$API_IMAGE" ] && [ -n "$PG_PASS" ] && [ -n "$NET_NAME" ]; then
        CONN="Host=postgres;Port=5432;Database=${PG_DB};Username=${PG_USER};Password=${PG_PASS}"
        if docker run --rm --network "$NET_NAME" -e "ConnectionStrings__Postgres=${CONN}" \
            "$API_IMAGE" dotnet SakuraFilter.Api.dll --migrate-db; then
            echo "    [OK] EF 迁移完成"
        else
            echo "❌ EF 迁移失败 (--migrate-db) — 已中止" >&2
            exit 1
        fi
    else
        echo "❌ 无法执行 EF 迁移 (API_IMAGE=$API_IMAGE NET_NAME=$NET_NAME PG_PASS=${PG_PASS:+set}) — 阻断部署" >&2
        echo "   原因排查: ①API 镜像未构建 (deploy-prod.sh 已先 build api) ②.env.prod 缺 API_IMAGE_TAG ③docker 网络未创建 ④PG_PASSWORD 未配置" >&2
        echo "   应急绕行: MIGRATION_NETWORK=<已验证网络名> SKIP_EF=1 bash scripts/migrate.sh (仅限明确授权)" >&2
        exit 1
    fi
elif [ "$MODE" = "list" ]; then
    echo "==> [1/2] EF Core 迁移: 由 API --migrate-db 模式管理 (__EFMigrationsHistory), 与 SQL 通道独立"
fi

# --- 校验 SQL 记录表存在 (2026-10-03 修复 P1: 原实现在这里 CREATE TABLE IF NOT EXISTS schema_migrations) ---
#   WHY 只校验、不自动建表: 原实现用的是另一张表名 schema_migrations (生产库不存在, 生产实际是
#     __sakura_migrations) 且会 IF NOT EXISTS 自动建出**空表** → 目录里全部 SQL 都被判定为"未应用"
#     而重跑, 其中 018_v2_legacy_data_cleanup.sql 含 TRUNCATE → 生产业务表被清空。
#   首次空库部署请走 docker-compose.prod.yml 的 db-migrate 服务 (backend/migrations/run-migrations.sh,
#     它才会 CREATE TABLE IF NOT EXISTS), 而不是本脚本。
MIGRATIONS_TABLE="__sakura_migrations"
if [ "$(psql -t -A -c "SELECT to_regclass('public.${MIGRATIONS_TABLE}') IS NOT NULL;" | tr -d ' ')" != "t" ]; then
    echo "❌ 迁移历史表 public.${MIGRATIONS_TABLE} 不存在 — 已中止 (禁止自动建表后重跑, 会导致 018 的 TRUNCATE 清空业务表)" >&2
    echo "   首次空库部署: 取消 docker-compose.prod.yml 中 db-migrate 服务注释, 走 run-migrations.sh 建表" >&2
    echo "   既有环境: 请人工确认为何历史表缺失 (连错库 / 表被删), 修复后再执行本脚本" >&2
    exit 1
fi

# --baseline 结构校验: 关键业务表/列存在才允许标记 (防误在不完整环境执行后永久跳过缺失迁移)
if [ "$MODE" = "baseline" ]; then
    CHECKS=(
        "SELECT 1 FROM products LIMIT 1"
        "SELECT 1 FROM cross_references LIMIT 1"
        "SELECT 1 FROM machine_applications LIMIT 1"
        "SELECT 1 FROM etl_progress_log LIMIT 1"
    )
    FAILED=0
    for sql in "${CHECKS[@]}"; do
        if ! psql -t -A -c "$sql" >/dev/null 2>&1; then
            echo "❌ 结构校验失败: $sql" >&2
            FAILED=1
        fi
    done
    if [ "$FAILED" = "1" ]; then
        echo "❌ baseline 中止: 数据库结构不完整 (缺关键表) — 不要标记, 先修复环境" >&2
        exit 1
    fi
    echo "    [OK] 关键表校验通过 (products/cross_references/machine_applications/etl_progress_log)"
fi

applied=0; skipped=0; pending=""
for f in "$MIGRATIONS_DIR"/*.sql; do
    name="$(basename "$f")"
    is_applied=$(psql -t -A -c "SELECT 1 FROM ${MIGRATIONS_TABLE} WHERE basename='${name}';")
    if [ "$is_applied" = "1" ]; then
        skipped=$((skipped+1))
        continue
    fi
    pending="$pending $name"
    if [ "$MODE" = "apply" ]; then
        echo "[APPLY] $name"
        psql -v ON_ERROR_STOP=1 < "$f" || { echo "❌ $name 执行失败, 已中止 (未记录, 修复后重跑)" >&2; exit 1; }
        psql -c "INSERT INTO ${MIGRATIONS_TABLE}(basename) VALUES ('${name}');" >/dev/null
        applied=$((applied+1))
    elif [ "$MODE" = "baseline" ]; then
        # 首次部署基线: DB 结构已与代码匹配 (历史手工应用), 只标记不执行
        echo "[BASELINE] $name"
        psql -c "INSERT INTO ${MIGRATIONS_TABLE}(basename) VALUES ('${name}') ON CONFLICT DO NOTHING;" >/dev/null
        applied=$((applied+1))
    fi
done

echo "-----------------------------------------"
case "$MODE" in
    apply)    echo "迁移完成: EF + SQL 应用 $applied, SQL 跳过 $skipped"; [ -n "$pending" ] && echo "SQL 已应用: $pending" ;;
    baseline) echo "基线完成: 标记 $applied 个 SQL 迁移为已应用 (后续新迁移将自动应用)" ;;
    list)     echo "SQL 未应用:$pending (共 $skipped 已应用)"; [ -z "$pending" ] && echo "(无待应用 SQL 迁移)" ;;
esac

# --- 迁移后结构验证 (V3 2026-08-25 codex v3: 不能只信脚本返回成功) ---
if [ "$MODE" = "apply" ]; then
    echo "==> 迁移后结构验证..."
    FAILED=0

    # 1. SQL 迁移历史表与目录一致 (全部已应用 + 无多余/幽灵记录)
    DIR_COUNT=$(ls "$MIGRATIONS_DIR"/*.sql 2>/dev/null | wc -l)
    DB_COUNT=$(psql -t -A -c "SELECT COUNT(*) FROM ${MIGRATIONS_TABLE};" 2>/dev/null | tr -d ' ')
    EXTRA=$(psql -t -A -c "SELECT basename FROM ${MIGRATIONS_TABLE};" 2>/dev/null | while read -r f; do
        [ -n "$f" ] && [ ! -f "$MIGRATIONS_DIR/$f" ] && echo "$f"
    done || true)
    if [ "$DIR_COUNT" = "$DB_COUNT" ] && [ "$DIR_COUNT" -gt 0 ] && [ -z "$EXTRA" ]; then
        echo "    [OK] ${MIGRATIONS_TABLE} 完整一致 ($DB_COUNT/$DIR_COUNT, 无多余记录)"
    else
        echo "❌ ${MIGRATIONS_TABLE} 不一致 (DB=$DB_COUNT 目录=$DIR_COUNT, 多余记录: ${EXTRA:-无}) — 迁移未全部记录或存在幽灵记录" >&2
        FAILED=1
    fi

    # 2. EF 历史表存在 + 关键列存在 (结构完整性)
    CHECKS=(
        "SELECT 1 FROM information_schema.tables WHERE table_name='__EFMigrationsHistory'"
        "SELECT 1 FROM information_schema.columns WHERE table_name='products' AND column_name='oem_no_display'"
        "SELECT 1 FROM information_schema.columns WHERE table_name='cross_references' AND column_name='oem_brand'"
        "SELECT 1 FROM information_schema.columns WHERE table_name='machine_applications' AND column_name='machine_brand'"
    )
    for sql in "${CHECKS[@]}"; do
        if [ "$(psql -t -A -c "$sql" 2>/dev/null | tr -d ' ')" != "1" ]; then
            echo "❌ 结构验证失败: $sql" >&2
            FAILED=1
        fi
    done
    if [ "$FAILED" = "0" ]; then
        echo "    [OK] 结构验证通过 (EF 历史表 + 关键列)"
    else
        echo "❌ 迁移后结构验证失败 — 不要启动 API, 修复后重跑" >&2
        exit 1
    fi
fi
