# 2026-12-16 备份链路 CRLF 缺陷（已修复）

## 症状

`_backups/daily-backup.log` 里 03:00 Windows 任务与 03:20 Docker cron 两条调度中至少一条失败：

- `pg_dump: error: ... FATAL: role "postgres\r" does not exist`
- `❌ 对象存储上传失败 (...)`，导致当天 R2 没有异地副本（远端最新只到 `sakurafilter_20261215_001052.dump`）。

## 根因

`.env.prod` 是 Windows CRLF 文件（46/46 行以 `\r\n` 结尾）。`scripts/backup-db.sh` / `migrate.sh` / `deploy-prod.sh` 用 `grep -oP '^KEY=\K.*' "$ENV_FILE" | tr -d '"'` 读取变量，`\r` 被保留在值里：

- `POSTGRES_USER=postgres\r` → 容器内 psql/pg_dump 找不到角色 `postgres\r`；
- 上传用的 endpoint / access key / secret 带 `\r` → `mc alias set` / `mc cp` 静默失败，脚本只打印笼统的「上传失败」。

## 修复

所有从 `.env.prod` 用 grep 读取的地方统一改为 `tr -d '"\r'`：

- `scripts/backup-db.sh`：`PG_USER`、`PG_DB`、`read_env_var()`（上传与远端清理共用）。
- `scripts/migrate.sh`：`PG_USER`、`PG_DB`、`PG_PASS`、`API_IMAGE_TAG`。
- `scripts/deploy-prod.sh`：传给 PowerShell schema 闸门的 `PG_DB_V`、`PG_USER_V`。

属于纯脚本修复，不需要重建 API/Web 镜像；cron 容器挂载仓库脚本，下一次 03:20 调度即可使用修复后的版本。

## 验证

1. `bash scripts/backup-db.sh --verify --upload --force` → 退出码 0；日志：
   - `✅ 备份完成: _backups/sakurafilter_20261216_125256.dump (224M)`
   - `✅ 归档校验通过: 472 个对象`
   - `✅ 已上传异地副本 (远端 stat 校验通过): sakurafilter-images-prod/db-backups/sakurafilter_20261216_125256.dump`
2. `mc ls` 远端确认对象存在（2026-12-16 04:54:40 UTC, 223MiB）。
3. 在 `sakura-backup-cron` 容器内执行 `bash scripts/backup-db.sh --verify` → 退出码 0，`pg_dump` 正常、归档校验 472 个对象，不再出现 `postgres\r`。

日志：`F:/sakura-analysis-20261207/backup-retry-20261216.log`、`backup-cron-verify-20261216.log`。
