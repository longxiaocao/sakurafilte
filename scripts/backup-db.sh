#!/usr/bin/env bash
# =============================================================
# 生产数据库每日备份脚本 (pg_dump 自定义格式, 保留 7 天)
#
# 用法:
#   bash scripts/backup-db.sh              # 备份一次
#   bash scripts/backup-db.sh --verify     # 备份 + pg_restore -l 校验归档可读
#   bash scripts/backup-db.sh --upload     # 备份 + 上传 MinIO 桶 (异机/多副本)
#   bash scripts/backup-db.sh --verify --upload  # 全开 (推荐每日任务)
#
# 调度 (Windows 生产机):
#   用任务计划程序注册每日 03:00 运行 (沙箱内无法注册系统级计划任务,
#   需在"任务计划程序" GUI 手动添加或使用 schtasks 提权执行):
#     Program:  C:\Program Files\Git\bin\bash.exe
#     Arguments: -lc "cd /f/sakurafilter-real && bash scripts/backup-db.sh --verify --upload"
#
# 恢复示例 (灾难恢复):
#   docker exec -i sakura-postgres pg_restore -U postgres -d sakurafilter \
#     -j 4 < _backups/sakurafilter_YYYYmmdd_HHMMSS.dump
# =============================================================
set -euo pipefail

cd "$(dirname "$0")/.."

ENV_FILE=".env.prod"
if [ ! -f "$ENV_FILE" ]; then
    echo "❌ 未找到 $ENV_FILE (备份脚本需读取 POSTGRES_* 连接信息)" >&2
    exit 1
fi

PG_USER=$(grep -oP '^POSTGRES_USER=\K.*' "$ENV_FILE" | tr -d '"')
PG_DB=$(grep -oP '^POSTGRES_DB=\K.*' "$ENV_FILE" | tr -d '"')
CONTAINER="${PG_CONTAINER:-sakura-postgres}"
BACKUP_DIR="${BACKUP_DIR:-_backups}"
KEEP_DAYS="${KEEP_DAYS:-7}"

VERIFY=""
UPLOAD=""
for a in "$@"; do
    [ "$a" = "--verify" ] && VERIFY=1
    # V3(2026-08-25) 上线审查: --upload 将备份上传 MinIO 桶 (异机/多副本, S3 兼容)
    [ "$a" = "--upload" ] && UPLOAD=1
done
[ "${1:-}" = "--verify" ] && VERIFY=1

STAMP=$(date +%Y%m%d_%H%M%S)
OUT_FILE="${BACKUP_DIR}/${PG_DB}_${STAMP}.dump"

mkdir -p "$BACKUP_DIR"

echo "==> 备份 $PG_DB (容器 $CONTAINER) → $OUT_FILE"

# WHY: 原实现先在容器内 pg_dump -f /tmp/... 再 docker cp 出来, 但在 Git Bash (MSYS) 下
#   "/tmp/x" 会被改写为 "C:/Users/.../Temp/x" 导致容器内写入失败; 改用 "//tmp" 规避后
#   docker cp 又把目标误判为目录, 生成 "<OUT_FILE>/sakura_backup_..." 而非文件, 校验读不到。
#   改为 stdout 流式输出: pg_dump 默认写 stdout, docker exec -i 直接重定向到宿主机文件,
#   完全绕开容器临时路径与 MSYS 转换, Linux CI / Windows Git Bash 均可靠。
docker exec -i "$CONTAINER" pg_dump -U "$PG_USER" -d "$PG_DB" -Fc > "$OUT_FILE"
if [ ! -s "$OUT_FILE" ]; then
    echo "❌ 备份文件为空或不存在: $OUT_FILE" >&2
    exit 1
fi

SIZE=$(du -h "$OUT_FILE" | cut -f1)
echo "✅ 备份完成: $OUT_FILE ($SIZE)"

if [ -n "$VERIFY" ]; then
    echo "==> 校验归档可读 (pg_restore -l)..."
    # WHY: 原实现用 docker run -v "$(pwd)/_backups:/backup:ro" 挂载, Git Bash 下 $(pwd)
    #   产出 /f/... POSIX 路径, Docker Desktop 无法挂载导致 /backup 不存在, 校验假失败。
    #   改用 stdin 管道传入容器内 pg_restore -l, 无需任何路径挂载。
    OBJS=$(docker run --rm -i postgres:16-alpine pg_restore -l < "$OUT_FILE" 2>/dev/null | wc -l)
    if [ "$OBJS" -eq 0 ]; then
        echo "❌ 归档校验失败: pg_restore -l 未列出任何对象" >&2
        exit 1
    fi
    echo "✅ 归档校验通过: $OBJS 个对象"
fi

# 清理超过 KEEP_DAYS 的旧备份 (只删本库文件, 不误删其他)
find "$BACKUP_DIR" -name "${PG_DB}_*.dump" -mtime "+${KEEP_DAYS}" -delete
echo "==> 已清理 ${KEEP_DAYS} 天前的 ${PG_DB} 备份"

# V3(2026-08-25) 上线审查 v4 (codex): 异机/多副本 — 备份上传对象存储
#   - endpoint 默认容器网络 http://minio:9000 (本机多副本); 真正异机配 BACKUP_S3_ENDPOINT (R2 等)
#   - REQUIRE_REMOTE_BACKUP=1 (默认): endpoint 是本机 (minio:9000/127.0.0.1/localhost) 时
#     **拒绝视为备份成功** — 未配 R2 的 --upload 直接失败 (防"同机备份成功"假象);
#     应急 REQUIRE_REMOTE_BACKUP=0 允许本机多副本 (仅限明确授权)
#   - 上传失败必须返回非零退出码 (任务计划监控退出码, 不能静默成功)
if [ -n "$UPLOAD" ]; then
    MINIO_ALIAS="backup-src"
    MINIO_BUCKET="${BACKUP_MINIO_BUCKET:-sakurafilter-backups}"
    # V3(2026-08-25) codex v5: BACKUP_S3_* 必须从 .env.prod 兜底读取 —
    #   原实现只读 shell 环境变量, 用户按文档写入 .env.prod 后脚本读不到 (阻断发布误判).
    #   读取链: 环境变量优先 (计划任务/手动 export) → .env.prod grep 兜底
    # WHY: grep 在变量缺失时返回 1, 在 set -e + 命令替换下会直接终止脚本 (而非走 :- 默认值)。
    #   用 "|| true" 包裹整个命令替换后再取默认值, 让缺省配置正确回退到本机 MinIO / .env.prod 凭据。
    read_env_var() { { grep -oP "^$1=\\K.*" "$ENV_FILE" 2>/dev/null || true; } | tr -d '"'; }
    BACKUP_S3_ENDPOINT="${BACKUP_S3_ENDPOINT:-$(read_env_var BACKUP_S3_ENDPOINT)}"
    BACKUP_S3_USER="${BACKUP_S3_USER:-$(read_env_var BACKUP_S3_USER)}"
    BACKUP_S3_PASS="${BACKUP_S3_PASS:-$(read_env_var BACKUP_S3_PASS)}"
    MINIO_ENDPOINT="${BACKUP_S3_ENDPOINT:-http://minio:9000}"
    MINIO_USER="${BACKUP_S3_USER:-$(read_env_var MINIO_ROOT_USER)}"
    MINIO_PASS="${BACKUP_S3_PASS:-$(read_env_var MINIO_ROOT_PASSWORD)}"

    # 异机强制: 判断 endpoint 是否本机 (未配 BACKUP_S3_ENDPOINT 或指向本机容器/回环)
    IS_LOCAL_ENDPOINT=0
    case "$MINIO_ENDPOINT" in
        *"minio:9000"*|*"127.0.0.1"*|*"localhost"*|*"localhost:9000"*) IS_LOCAL_ENDPOINT=1 ;;
    esac
    if [ "$IS_LOCAL_ENDPOINT" = "1" ] && [ "${REQUIRE_REMOTE_BACKUP:-1}" = "1" ]; then
        echo "❌ REQUIRE_REMOTE_BACKUP=1 且 endpoint=$MINIO_ENDPOINT 是本机 MinIO (仅多副本, 非异机)" >&2
        echo "   生产必须配置 BACKUP_S3_ENDPOINT=https://<R2 或异地对象存储> + BACKUP_S3_USER/PASS" >&2
        echo "   应急: REQUIRE_REMOTE_BACKUP=0 允许本机多副本 (仅限明确授权)" >&2
        exit 1
    fi

    if docker exec sakura-minio sh -c 'command -v mc >/dev/null' 2>/dev/null; then
        echo "==> 上传备份到 $MINIO_ENDPOINT / $MINIO_BUCKET ..."
        # mc cp 不支持 stdin 管道 → 先 docker cp 进 minio 容器, 再 mc cp, 最后清理
        # WHY: docker cp 的容器内目标路径不经过 MSYS 转换 (用 /tmp), 但 docker exec 的参数
        #   会被 Git Bash 改写 "/tmp/x" → "C:/Users/.../Temp/x" (用 //tmp)。两者指向容器同一文件。
        TMP_CP="/tmp/$(basename "$OUT_FILE")"
        TMP_EXEC="//tmp/$(basename "$OUT_FILE")"
        if docker cp "$OUT_FILE" "sakura-minio:$TMP_CP" \
            && docker exec sakura-minio mc alias set "$MINIO_ALIAS" "$MINIO_ENDPOINT" "$MINIO_USER" "$MINIO_PASS" >/dev/null 2>&1 \
            && docker exec sakura-minio mc mb --ignore-existing "$MINIO_ALIAS/$MINIO_BUCKET" >/dev/null 2>&1 \
            && docker exec sakura-minio mc cp "$TMP_EXEC" "$MINIO_ALIAS/$MINIO_BUCKET/" >/dev/null; then
            docker exec sakura-minio rm -f "$TMP_EXEC" 2>/dev/null || true
            if [ "$IS_LOCAL_ENDPOINT" = "1" ]; then
                echo "✅ 已上传本机 MinIO 副本 (REQUIRE_REMOTE_BACKUP=0 应急模式): $MINIO_BUCKET/$(basename "$OUT_FILE")"
            else
                echo "✅ 已上传异地副本: $MINIO_BUCKET/$(basename "$OUT_FILE")"
            fi
        else
            docker exec sakura-minio rm -f "$TMP_EXEC" 2>/dev/null || true
            echo "❌ 对象存储上传失败 (endpoint=$MINIO_ENDPOINT bucket=$MINIO_BUCKET) — 本地备份仍有效, 但按失败处理" >&2
            exit 1
        fi
    else
        echo "❌ MinIO 容器无 mc — 请求了 --upload 但无法上传, 按失败处理 (可手动上传 $OUT_FILE 至 R2)" >&2
        exit 1
    fi
fi

# 列出当前保留
echo "==> 当前备份:"
ls -lht "$BACKUP_DIR"/"${PG_DB}"_*.dump 2>/dev/null | awk '{print "   ", $5, $9}'
