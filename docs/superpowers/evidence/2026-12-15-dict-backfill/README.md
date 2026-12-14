# 2026-12-15 空字典回填（dict_product_name2 / dict_engine）+ 备份清理决策

## 1. 背景与回填前状态

生产库 `sakurafilter`（容器 `sakura-postgres`）7 张字典表中两张为空（`n_live_tup` 统计滞后，已用精确 `count(*)` 复核）：

| 表 | 回填前 | 来源表 | 回填后 |
|---|---|---|---|
| `dict_product_name2` | 0 | `products.product_name_2` 去重非空 | 16 |
| `dict_engine` | 0 | `machine_applications(engine_brand, engine_type)` 去重 | 13,515 |

其他字典表现状（参照）：`dict_type` 11、`dict_product_name1` 139、`dict_media` 9、`dict_oem_no3` 146,320、`dict_machine` 0（未在本次范围）。

## 2. 待回填数据（已导出完整清单）

- `backfill_dict_product_name2.csv` — 16 行，含源表引用数。全部值：
  - Hydraulic Filter(2,798)、Din Pressure Filter(145)、Din Return Filter(83)、0.01 Mic Sub Micro Filter(36)、0.01 Mic Micro Filter(26)、0.1 Mic Micro Filter(14)、0.5 Mic Micro Filter(9)、0.01 Mic Particle Filter(8)、0.001 Mic Micro Filter(6)、0.01 Mic Sterile Filter(4)、Air Filter(2)、Plastic Bag(1)、Suction Nozzle(1)、Vacuum Nozzle(1)、Oil Filter(1)、Filtro Idraulico(1)
  - 数据质量：0 条首尾空白、0 组大小写重复。
- `backfill_dict_engine.csv` — 13,515 行（446 个品牌；13,269 条含 engine_type + 246 条仅品牌）。头部品牌组合数：Kubota 1,294 / Yanmar 970 / Cummins 823 / Deutz 823 / Perkins 730 / Volvo 477 / Isuzu 471 / John Deere 438 / Caterpillar 413 / Iveco 405。
  - 数据质量：0 条 brand 首尾空白、0 条 type 首尾空白。
  - 疑似脏值 7 组（`0Hv`、`2.7T`、`2024-01-01`、`404J-E22T`、`49 Awf`、`4Jj1-Tc`、`97/68 Ec`，共 45 条源记录，来自 MERLO 等机型的列错位）：**决定保留**，字典与源表保持一致，删除属源数据清洗（另行治理），不在此次字典回填里隐性剔除。

## 3. 备份

- 回填前表级备份：`pre_backfill_dicts.sql`（pg_dump，两表结构 + 空数据）。
- 回填后表级备份：`post_backfill_dicts.sql`（13,531 行数据，可用于逐行回滚 `DELETE` 或整表还原）。
- 全库备份：每日 03:20 调度 `_backups/sakurafilter_20261215_001052.dump`（224M）已存在；本次部署前 `deploy-prod.sh` 仍会再执行一次 `backup-db.sh --verify --upload`。

## 4. 回填执行（单事务，幂等）

```sql
BEGIN;
INSERT INTO dict_product_name2 (product_name_2, sort_order, created_at, updated_at)
SELECT value, (row_number() OVER (ORDER BY value) * 10)::int, now(), now()
FROM (SELECT DISTINCT product_name_2 AS value FROM products
      WHERE product_name_2 IS NOT NULL AND product_name_2 <> '') s
ON CONFLICT (product_name_2) DO NOTHING;

INSERT INTO dict_engine (engine_brand, engine_type, sort_order, created_at, updated_at)
SELECT engine_brand, et, (row_number() OVER (ORDER BY engine_brand, et NULLS LAST) * 10)::int, now(), now()
FROM (SELECT DISTINCT engine_brand, NULLIF(engine_type, '') AS et FROM machine_applications
      WHERE engine_brand IS NOT NULL AND engine_brand <> '') s
ON CONFLICT (engine_brand, engine_type) DO NOTHING;
COMMIT;
```

结果：`INSERT 0 16` / `INSERT 0 13515`。`sort_order` 10..160 与 10..135150，无空洞；`deleted_at` 全 NULL。

## 5. 验证

- 数据库：`dict_product_name2` 16 行、`dict_engine` 13,515 行，min/max sort_order 连续。
- 生产 API（admin 登录后）：
  - `GET /api/admin/dict/product-name2s?limit=3` → total=16，items 首 3 条正确；
  - `GET /api/admin/dict/engines?limit=3` → total=13515，items 首 3 条正确；
  - `GET /api/admin/dict/engines/typeahead?q=kubota&limit=3` → 返回 Kubota 匹配项。
- 浏览器（Playwright 登录生产后台）：
  - `/admin/dict/product-name2s`：渲染 16 行，首行 `0.001 Mic Micro Filter`，页脚「共 16 条 (启用 16, 软删 0)」，0 console error。
  - `/admin/dict/engines`：首屏 500 行（列表接口默认 limit=500），首行 `0Hv`，0 console error。
  - ⚠️ 发现并修复缺陷：回填后页脚原先把已加载 500 条里的启用数当总启用数，显示「共 13515 条 (启用 500, 软删 13015)」——大字典（`dict_oem_no3` 14 万条同样受影响）会把未加载项误报为软删。已改为后端返回 `activeTotal`（`CountAsync(q, false)`），前端 `activeCount` 优先使用后端值。

## 6. 备份清理决策

`_backups/` 清理前 52 个 `.dump` 共 12G（磁盘 76%）。决策：**只删同日重复的自动命名备份（`sakurafilter_YYYYMMDD_HHMMSS.dump`，日期 ≤ 2026-12-09），保留每日最新一份；里程碑命名备份、2026-12-10 起全部备份、`pre_backfill_dicts.sql` 等全部保留。**

- 删除 34 个文件，释放 7.40 GiB（清单：`backup-prune-manifest.txt`，含 KEEP 3 / DELETE 34）。
- 清理后：`_backups` 18 个 dump、3.9G；磁盘 75%（130G 可用）。

## 7. 变更文件

- `backend/src/SakuraFilter.Api/Endpoints/DictionaryEndpoints.cs`：8 个字典列表接口响应新增 `activeTotal`。
- `frontend/src/composables/useDictManager.ts`：`activeCount` 使用后端 `activeTotal`，旧接口缺失字段时回退本地统计。

## 8. 生产部署与最终验证（revision `76572fb`）

- 部署脚本 9/9 通过（备份含 R2 副本、API/Web 镜像 revision 校验一致、EF 迁移 0 应用 / SQL 51 跳过、schema 闸门、`/health/ready` 200、业务探针含 hits）。
- 镜像：`sakurafilter-api:1.0.65-76572fb` / `sakurafilter-web:1.0.73-76572fb`。
- 生产 API：`product-name2s` total=16 activeTotal=16；`engines` total=13515 activeTotal=13515；`oem-no3s` total=146320 activeTotal=146320。
- 生产浏览器（Playwright，0 console error）：
  - `/admin/dict/product-name2s` → 16 行，页脚「共 16 条 (启用 16, 软删 0)」；
  - `/admin/dict/engines` → 首屏 500 条，页脚「共 13515 条 (启用 13515, 软删 0)」；
  - `/admin/dict/oem-no3s` → 首屏 500 条，页脚「共 146320 条 (启用 146320, 软删 0)」。
- CI（提交 `76572fb`）：CI / E2E Tests / docker / Frontend Audit Regression 四个工作流全部 success。
- 门禁栈 5148（Release DLL，连 perf PG 25432 `spike_test_v3` + 本机 Meili 27700 / MinIO 25900）已随新代码重启，`/health/ready` healthy、5175 代理 200。
