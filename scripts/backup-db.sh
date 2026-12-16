#!/usr/bin/env bash
# =============================================================
# 生产数据库每日备份脚本 (pg_dump 自定义格式, 保留 7 天)
#
# 用法:
#   bash scripts/backup-db.sh              # 备份一次
#   bash scripts/backup-db.sh --verify     # 备份 + pg_restore -l 校验归档可读
#   bash scripts/backup-db.sh --upload     # 备份 + 上传 MinIO 桶 (异机/多副本)
#   bash scripts/backup-db.sh --verify --upload  # 全开 (推荐每日任务)
#   bash scripts/backup-db.sh --verify --upload --force  # 忽略当日去重锁, 强制再备份一次
#   bash scripts/backup-db.sh --verify --upload --cleanup-remote  # 备份+上传+预览远端过期项 (dry-run)
#   bash scripts/backup-db.sh --verify --upload --cleanup-remote --cleanup-apply  # 备份+上传+真删过期项
#
# 远端保留策略 (2026-12-09 新增, 消除 R2 对象无限累积):
#   REMOTE_KEEP_DAYS=30 (默认) — 删除远端超过 N 天的 ${PG_DB}_*.dump
#   安全设计: 默认 dry-run; 按文件名日期判断; 前缀硬校验; 永远保留最近 MIN_REMOTE_KEEP=3 个。
#
# 调度 (Windows 生产机, 2026-12-09 已注册):
#   计划任务名: SakuraFilter-Daily-DB-Backup, 每日 03:00
#   手工重建命令 (Git Bash, 不需 GUI):
#     schtasks //create //tn "SakuraFilter-Daily-DB-Backup" //sc daily //st 03:00 //f \
#       //tr "\"C:\Program Files\Git\bin\bash.exe\" -lc \"cd /f/sakurafilter-real && bash scripts/backup-db.sh --verify --upload >> _backups/daily-backup.log 2>&1\""
#   手工触发: schtasks //run //tn "SakuraFilter-Daily-DB-Backup"
#
# 异机备份 (生产必配, 见 .env.prod):
#   BACKUP_S3_ENDPOINT=https://<R2 endpoint>   BACKUP_S3_USER=<key id>   BACKUP_S3_PASS=<secret>
#   BACKUP_MINIO_BUCKET=既有桶名                BACKUP_S3_PREFIX=db-backups/  (可选, 前缀隔离)
#   REQUIRE_REMOTE_BACKUP=1 (默认) 时, endpoint 为本机则直接阻断发布。
#
# 恢复示例 (灾难恢复):
#   docker exec -i sakura-postgres pg_restore -U postgres -d sakurafilter \
#     -j 4 < _backups/sakurafilter_YYYYmmdd_HHMMSS.dump
# =============================================================
set -euo pipefail

# 🔧 fix(2026-12-10): --help 必须在任何副作用 (读 env / 建目录 / pg_dump) 之前处理。
#   根因: 原脚本的参数循环只识别 --verify/--upload/--force/..., 未知参数被静默忽略,
#         于是 `bash scripts/backup-db.sh --help` 会真的跑一次完整备份 (生产机上尤其危险 —
#         表现为"我只是想看用法, 结果生成了一个 223MiB dump 并可能触发上传")。
#   修法: 参数解析前先扫描 -h/--help, 打印用法后立即 exit 0, 零副作用。
print_help() {
    cat <<'HELP'
用法: bash scripts/backup-db.sh [选项]

  (无参数)            备份一次 (pg_dump 自定义格式, 保留 KEEP_DAYS 天)
  --verify            备份后用 pg_restore -l 校验归档可读
  --upload            备份后上传 MinIO/R2 桶 (异机副本)
  --verify --upload   全开 (每日任务推荐)
  --force             忽略当日去重锁, 强制再备份一次
  --cleanup-remote    预览远端过期备份 (dry-run, 需配合 --upload)
  --cleanup-apply     真正删除远端过期备份 (需配合 --cleanup-remote)
  -h, --help          显示本帮助并退出 (不执行任何备份)

环境变量 (可选, 有默认值):
  PG_CONTAINER        默认 sakura-postgres
  BACKUP_DIR          默认 _backups
  KEEP_DAYS           默认 7
  REMOTE_KEEP_DAYS    默认 30
  MIN_REMOTE_KEEP     默认 3

注意: 本脚本会连接生产数据库; 除 --help 外任何调用都会产生备份文件。
HELP
}

for a in "$@"; do
    case "$a" in
        -h|--help) print_help; exit 0 ;;
    esac
done

cd "$(dirname "$0")/.."

ENV_FILE=".env.prod"
if [ ! -f "$ENV_FILE" ]; then
    echo "❌ 未找到 $ENV_FILE (备份脚本需读取 POSTGRES_* 连接信息)" >&2
    exit 1
fi

# fix(2026-12-16): .env.prod 是 Windows CRLF 文件, grep 取到的值带尾部 \r,
#   会让 cron 容器的 psql/pg_dump 报 role "postgres\r" does not exist,
#   也让 R2 alias/token 失效导致异地上传静默失败。所有 env 读取必须去掉 \r。
PG_USER=$(grep -oP '^POSTGRES_USER=\K.*' "$ENV_FILE" | tr -d '"\r')
PG_DB=$(grep -oP '^POSTGRES_DB=\K.*' "$ENV_FILE" | tr -d '"\r')
CONTAINER="${PG_CONTAINER:-sakura-postgres}"
BACKUP_DIR="${BACKUP_DIR:-_backups}"
KEEP_DAYS="${KEEP_DAYS:-7}"

VERIFY=""
UPLOAD=""
FORCE=""
CLEANUP_REMOTE=""
CLEANUP_APPLY=""
for a in "$@"; do
    [ "$a" = "--verify" ] && VERIFY=1
    # V3(2026-08-25) 上线审查: --upload 将备份上传 MinIO 桶 (异机/多副本, S3 兼容)
    [ "$a" = "--upload" ] && UPLOAD=1
    # 2026-12-09: Windows 计划任务 + Docker cron 双调度源, 用当日锁去重
    [ "$a" = "--force" ] && FORCE=1
    # 2026-12-09: 远端过期备份清理 (默认 dry-run, --cleanup-apply 才真删)
    [ "$a" = "--cleanup-remote" ] && CLEANUP_REMOTE=1
    [ "$a" = "--cleanup-apply" ] && CLEANUP_APPLY=1
    # 注: 清理作为 --upload 流程的附加项 (配合 --upload 使用), 不单独跳过备份。
done
[ "${1:-}" = "--verify" ] && VERIFY=1

# 当日去重锁: 只在 --upload 成功后写入 (纯本地备份不影响调度)。
# WHY: Windows 计划任务(交互式登录)与 Docker cron(常驻)是两个独立调度源,
#   两者都可能在同一天触发; 不加锁会重复上传 223MiB 备份并污染 R2 前缀。
TODAY=$(date +%Y%m%d)
STAMP_FILE="${BACKUP_DIR}/.last_success_stamp"
if [ -z "$FORCE" ] && [ -n "$UPLOAD" ] && [ -f "$STAMP_FILE" ] \
    && [ "$(cat "$STAMP_FILE" 2>/dev/null)" = "$TODAY" ]; then
    echo "✅ 今日 ($TODAY) 已成功备份并上传异地副本, 跳过重复执行 (--force 可强制)"
    exit 0
fi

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

# .env.prod 读取函数 (上传块与远端清理块共用; 必须定义在两者之前)
# WHY: grep 变量缺失时返回 1, 在 set -e + 命令替换下会直接终止脚本 —
#   用 "|| true" 包裹后再取默认值, 让缺省配置正确回退。
read_env_var() { { grep -oP "^$1=\\K.*" "$ENV_FILE" 2>/dev/null || true; } | tr -d '"\r'; }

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
    # V3(2026-08-25) codex v5: 备份配置必须从 .env.prod 兜底读取 —
    #   原实现只读 shell 环境变量, 按文档写入 .env.prod 后脚本读不到 (阻断发布误判)。
    #   读取链: 环境变量优先 (计划任务/手动 export) → .env.prod grep 兜底 → 默认值。
    # WHY: grep 在变量缺失时返回 1, 在 set -e + 命令替换下会直接终止脚本 (而非走 :- 默认值)。
    #   用 "|| true" 包裹整个命令替换后再取默认值。
    # WHY(2026-12-09): BACKUP_MINIO_BUCKET / BACKUP_S3_PREFIX 原先漏了兜底,
    #   导致 .env.prod 配了 R2 桶和前缀却仍用默认值 sakurafilter-backups → 上传失败。
    # 注: read_env_var 已提到顶层 (备份完成处), 供上传块与远端清理块共用。
    MINIO_ALIAS="backup-src"
    BACKUP_S3_ENDPOINT="${BACKUP_S3_ENDPOINT:-$(read_env_var BACKUP_S3_ENDPOINT)}"
    BACKUP_S3_USER="${BACKUP_S3_USER:-$(read_env_var BACKUP_S3_USER)}"
    BACKUP_S3_PASS="${BACKUP_S3_PASS:-$(read_env_var BACKUP_S3_PASS)}"
    MINIO_BUCKET="${BACKUP_MINIO_BUCKET:-$(read_env_var BACKUP_MINIO_BUCKET)}"
    MINIO_BUCKET="${MINIO_BUCKET:-sakurafilter-backups}"
    # 可选前缀: 当复用既有桶 (如 R2 媒体桶) 时, 用前缀把备份与业务对象隔离。
    # 规范化为 "xxx/"; 空值表示直接放桶根。默认 sakurafilter-backups 桶无需前缀。
    BACKUP_S3_PREFIX="${BACKUP_S3_PREFIX:-$(read_env_var BACKUP_S3_PREFIX)}"
    if [ -n "$BACKUP_S3_PREFIX" ]; then
        BACKUP_S3_PREFIX="$(printf '%s' "$BACKUP_S3_PREFIX" | sed -e 's|^/*||' -e 's|/*$||')/"
    fi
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
        REMOTE_DIR="$MINIO_ALIAS/$MINIO_BUCKET/${BACKUP_S3_PREFIX}"
        REMOTE_OBJ="${REMOTE_DIR}$(basename "$OUT_FILE")"
        echo "==> 上传备份到 $MINIO_ENDPOINT / $MINIO_BUCKET/${BACKUP_S3_PREFIX} ..."
        # mc cp 不支持 stdin 管道 → 先 docker cp 进 minio 容器, 再 mc cp, 最后清理
        # WHY: docker cp 的容器内目标路径不经过 MSYS 转换 (用 /tmp), 但 docker exec 的参数
        #   会被 Git Bash 改写 "/tmp/x" → "C:/Users/.../Temp/x" (用 //tmp)。两者指向容器同一文件。
        TMP_CP="/tmp/$(basename "$OUT_FILE")"
        TMP_EXEC="//tmp/$(basename "$OUT_FILE")"
        upload_ok=0
        if docker cp "$OUT_FILE" "sakura-minio:$TMP_CP" \
            && docker exec sakura-minio mc alias set "$MINIO_ALIAS" "$MINIO_ENDPOINT" "$MINIO_USER" "$MINIO_PASS" >/dev/null 2>&1; then
            # WHY(2026-12-09): 生产 R2 token 只有对象读写权限, 无 ListBuckets/CreateBucket,
            #   mc mb --ignore-existing 对已存在桶仍会 Access Denied。
            #   故建桶不再是上传的硬前置 — 仅在桶确实不存在且 token 有权限时才会成功;
            #   上传成败一律以 mc cp 退出码 + mc stat 远端回读为准, 避免"同机假成功"。
            docker exec sakura-minio mc mb --ignore-existing "$MINIO_ALIAS/$MINIO_BUCKET" >/dev/null 2>&1 || true
            if docker exec sakura-minio mc cp "$TMP_EXEC" "$REMOTE_DIR" >/dev/null 2>&1 \
                && docker exec sakura-minio mc stat "$REMOTE_OBJ" >/dev/null 2>&1; then
                upload_ok=1
            fi
        fi
        docker exec sakura-minio rm -f "$TMP_EXEC" 2>/dev/null || true
        if [ "$upload_ok" -eq 1 ]; then
            if [ "$IS_LOCAL_ENDPOINT" = "1" ]; then
                echo "✅ 已上传本机 MinIO 副本 (REQUIRE_REMOTE_BACKUP=0 应急模式): $MINIO_BUCKET/${BACKUP_S3_PREFIX}$(basename "$OUT_FILE")"
            else
                echo "✅ 已上传异地副本 (远端 stat 校验通过): $MINIO_BUCKET/${BACKUP_S3_PREFIX}$(basename "$OUT_FILE")"
            fi
        else
            echo "❌ 对象存储上传失败 (endpoint=$MINIO_ENDPOINT bucket=$MINIO_BUCKET prefix=$BACKUP_S3_PREFIX) — 本地备份仍有效, 但按失败处理" >&2
            exit 1
        fi
    else
        echo "❌ MinIO 容器无 mc — 请求了 --upload 但无法上传, 按失败处理 (可手动上传 $OUT_FILE 至 R2)" >&2
        exit 1
    fi
    # 只有备份 + 校验 + 异地上传全部成功才写当日锁; 失败不写锁, 下个调度源可重试。
    printf '%s\n' "$TODAY" > "$STAMP_FILE"
fi

# =============================================================
# 远端过期备份清理 (2026-12-09)
# 背景: 本地 KEEP_DAYS=7 已清理, 但 R2 副本无清理, 按 223MiB/次持续累积。
# 安全设计 (防误删媒体桶业务对象):
#   1) 默认 dry-run, 必须显式 --cleanup-apply 才真删
#   2) 只匹配 ^${PG_DB}_YYYYmmdd_HHMMSS\.dump$ 严格文件名 (按文件名日期判断,
#      不用 mc ls 的 UTC 时间戳 — 时区/上传延迟会误判)
#   3) 桶名不含 backup 且无前缀隔离 → 拒绝清理 (防误删媒体桶根)
#   4) 永远保留最近 MIN_REMOTE_KEEP 个 (即使全部超期也不删空)
# =============================================================
if [ -n "$CLEANUP_REMOTE" ]; then
    # 读取链与上传块一致: 环境变量优先 → .env.prod 兜底
    MINIO_ALIAS="backup-src"
    _cleanup_endpoint="${BACKUP_S3_ENDPOINT:-$(read_env_var BACKUP_S3_ENDPOINT)}"
    _cleanup_user="${BACKUP_S3_USER:-$(read_env_var BACKUP_S3_USER)}"
    _cleanup_pass="${BACKUP_S3_PASS:-$(read_env_var BACKUP_S3_PASS)}"
    _cleanup_bucket="${BACKUP_MINIO_BUCKET:-$(read_env_var BACKUP_MINIO_BUCKET)}"
    _cleanup_bucket="${_cleanup_bucket:-sakurafilter-backups}"
    _cleanup_prefix="${BACKUP_S3_PREFIX:-$(read_env_var BACKUP_S3_PREFIX)}"
    if [ -n "$_cleanup_prefix" ]; then
        _cleanup_prefix="$(printf '%s' "$_cleanup_prefix" | sed -e 's|^/*||' -e 's|/*$||')/"
    fi

    # 安全闸门: 非备份桶 + 无前缀隔离 = 拒绝 (宁可不清理, 不可误删业务对象)
    _scope_safe=0
    case "$_cleanup_bucket" in *backup*) _scope_safe=1 ;; esac
    [ -n "$_cleanup_prefix" ] && _scope_safe=1
    if [ "$_scope_safe" -ne 1 ]; then
        echo "❌ 拒绝清理: 桶 '$_cleanup_bucket' 非备份桶且 BACKUP_S3_PREFIX 为空" >&2
        echo "   — 无法确定清理范围, 为防止误删业务对象而中止" >&2
        exit 1
    fi

    REMOTE_KEEP_DAYS="${REMOTE_KEEP_DAYS:-30}"
    MIN_REMOTE_KEEP="${MIN_REMOTE_KEEP:-3}"
    echo "==> 远端清理扫描: $_cleanup_bucket/$_cleanup_prefix (保留 ${REMOTE_KEEP_DAYS} 天, 至少 ${MIN_REMOTE_KEEP} 个)"

    if ! docker exec sakura-minio sh -c 'command -v mc >/dev/null' 2>/dev/null; then
        echo "❌ MinIO 容器无 mc, 无法清理" >&2
        exit 1
    fi
    if ! docker exec sakura-minio mc alias set "$MINIO_ALIAS" "$_cleanup_endpoint" "$_cleanup_user" "$_cleanup_pass" >/dev/null 2>&1; then
        echo "❌ mc alias 设置失败, 中止清理" >&2
        exit 1
    fi

    REMOTE_DIR="$MINIO_ALIAS/$_cleanup_bucket/$_cleanup_prefix"
    # 严格文件名过滤: 只认本库备份对象, 其它前缀/格式一律不碰
    _list=$(docker exec sakura-minio mc ls --recursive "$REMOTE_DIR" 2>/dev/null \
        | awk '{print $NF}' \
        | grep -E "^${PG_DB}_[0-9]{8}_[0-9]{6}\.dump$" \
        | sort || true)
    _total=$(printf '%s\n' "$_list" | grep -c . || true)
    echo "    匹配的备份对象: $_total 个"

    if [ "$_total" -le "$MIN_REMOTE_KEEP" ]; then
        echo "✅ 对象数 ($_total) ≤ MIN_REMOTE_KEEP ($MIN_REMOTE_KEEP), 无需清理"
    else
        _cutoff=$(date -d "-${REMOTE_KEEP_DAYS} days" +%Y%m%d)
        _kept=0
        _expired=0
        _deleted=0
        # 字典序倒序 = 时间倒序; 前 N 个无条件保留
        for _obj in $(printf '%s\n' "$_list" | sort -r); do
            if [ "$_kept" -lt "$MIN_REMOTE_KEEP" ]; then
                _kept=$((_kept + 1))
                continue
            fi
            _obj_date=$(printf '%s' "$_obj" | sed -E "s/^${PG_DB}_([0-9]{8})_.*/\1/")
            # 字符串比较 YYYYMMDD, 避免 bash 算术的前导零八进制陷阱
            if [[ "$_obj_date" < "$_cutoff" ]]; then
                _expired=$((_expired + 1))
                if [ -n "$CLEANUP_APPLY" ]; then
                    if docker exec sakura-minio mc rm "$REMOTE_DIR$_obj" >/dev/null 2>&1; then
                        echo "    🗑  已删除: $_obj (日期 $_obj_date)"
                        _deleted=$((_deleted + 1))
                    else
                        echo "    ❌ 删除失败: $_obj (保留, 下次重试)" >&2
                    fi
                else
                    echo "    [DRY-RUN] 将删除: $_obj (日期 $_obj_date)"
                fi
            fi
        done
        if [ -n "$CLEANUP_APPLY" ]; then
            echo "✅ 远端清理完成: 过期 $_expired 个, 实删 $_deleted 个"
        else
            echo "✅ DRY-RUN 完成: 过期 $_expired 个 (未删除, 加 --cleanup-apply 执行)"
        fi
    fi
fi

# 列出当前保留
echo "==> 当前备份:"
ls -lht "$BACKUP_DIR"/"${PG_DB}"_*.dump 2>/dev/null | awk '{print "   ", $5, $9}'
