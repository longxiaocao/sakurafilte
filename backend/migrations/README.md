# SQL 迁移脚本约定

本目录存放手写 SQL 迁移，由 `backend/migrations/run-migrations.sh` / `scripts/migrate.sh` 按 `public.__sakura_migrations(basename)` 历史表幂等执行。

## 1. 文件头标注（强制）

每个 `.sql` 文件**前 200 字符**必须包含以下两类标注之一，说明重跑语义：

- 一次性脚本（含 `DELETE` / `TRUNCATE` / 不可逆数据修正）：`-- 一次性脚本,不可重跑`
- 幂等脚本（纯 `CREATE TABLE IF NOT EXISTS` / `ADD COLUMN IF NOT EXISTS` / `OR REPLACE`）：`-- idempotent 可重跑`

理由：`spike-test/_test_p2_migration.py` 用例 1 机械校验该约定；历史上未标注的 `018_v2_legacy_data_cleanup.sql` 曾被 `db-migrate` 反复执行并清空业务表（ADR #34）。新增迁移漏标会导致 CI 回归失败。

模板：

```sql
-- 一次性脚本,不可重跑 (简述用途与影响表)
-- 文件: <NNN>_<name>.sql
```

## 2. 编号全局唯一

迁移编号在全仓唯一，禁止不同分支复用同一编号。历史上 `026_etl_progress_log_add_auto_generated_mr1.sql` 与 `026_product_images_show_dimension.sql` 撞号，后者已改名为 `041_...`（前者改 `041` 的对照见 `041` 文件头）。CI 校验见 `scripts/check-migration-uniqueness.ps1`。

## 3. 部署前 schema 闸门

`scripts/preflight-schema-check.ps1` 在部署前比对「目录中所有迁移 basename」与「目标库 `__sakura_migrations` 登记」，并校验迁移声明的表/列在 `information_schema` 中真实存在。失败即禁止部署，已接入 `scripts/deploy-prod.sh`。

## 4. 相关文件

- `backend/migrations/run-migrations.sh`：按历史表执行迁移
- `scripts/migrate.sh`：与 `run-migrations.sh` 共用 `__sakura_migrations`，表缺失即 fail-fast
- `scripts/check-migration-uniqueness.ps1`：编号唯一性校验
- `scripts/preflight-schema-check.ps1`：部署前 schema 闸门
- `spike-test/_test_p2_migration.py`：迁移头注释回归用例
- `.ai/decisions.md` ADR #34 / ADR #72：幂等化与部署前 schema 检查背景

## 5. 已知限制：EF 模型快照与手写 SQL 迁移双轨

`dotnet ef migrations has-pending-model-changes` 恒返回 `true`：`typeahead_dict`、`machine_mr1_bindings` 等表由手写 SQL 迁移建立，从不进入 `ProductDbContextModelSnapshot`。当前运行路径不调用 `EnsureCreated` / 自动 EF 迁移，因此不影响线上；该命令**不可**作为门禁使用。部署一致性由第 3 节的 `preflight-schema-check.ps1`（目标库 `information_schema` 实测）保证。
