# OEM 目录产品管理字段来源审计

## 审计范围

- 对象：`GET /api/admin/oem-catalog/product-management` 列表字段与 `AdminProductsView.vue` 列定义。
- 方式：只读查询生产 PostgreSQL（`catalog` / `staging` 两层），不写入、不改结构。
- 目标：确认 OEM NO 1、OEM NO 3、尺寸、D7/D8、Media、MediaModel、MR.1 的来源与空值约束。

## 字段来源映射

| 列表字段 | 接口来源 | 原始来源 | 说明 |
| --- | --- | --- | --- |
| `oemNoDisplay`（OEM NO 1） | `catalog.oem_products.oem_no_1_display` | `staging.oem_numbers_raw.oem_no_1_raw` 去重后的展示值 | 保留原始空格与斜杠（如 `ASP 000303AA032`、`CR 125/6`），关联用 `oem_no_1_normalized` |
| `oemBrand`（OEM Brand） | `catalog.oem_cross_references.oem_brand` 聚合 | `staging.oem_numbers_raw.oem_brand` | 交叉号品牌，多值以 `, ` 拼接 |
| `oemNo3`（OEM NO 3） | `catalog.oem_cross_references.oem_no_3` 聚合 | `staging.oem_numbers_raw.oem_no_3` | 仅交叉号，绝不回填 OEM NO 1 |
| `productName1` | 覆盖值优先，否则 `product_name_candidates[0]` | `staging.product_specs_raw.product_name_1` | 目录编辑保存后走 `catalog.oem_product_overrides` |
| `type` | `catalog.oem_products.product_category` | 分类评分规则结果 | 为 `null` 时不显示占位 |
| `mr1` | 常量 `null` | 无 | `catalog.oem_products` 无 MR.1 列，`catalog.oem_mr1_mappings` 当前 0 行 |
| `oem2` | 常量 `null` | 无 | 三张原始表均无 OEM 2 列 |
| `d1Mm`–`d4Mm`、`h1Mm`–`h4Mm` | `catalog.spec_number(effective_spec_payload, 'dX'/'hX')` | `staging.product_specs_raw.raw_payload` 中 `"97.5 mm"` 形式文本 | 解析为数值，单位统一毫米 |
| `d7Thread` / `d8Thread` | `effective_spec_payload->>'d7' / 'd8'` | 同上 | 螺纹/特殊尺寸，保留原文 |
| `media` | `effective_spec_payload->>'media'` | 同上 | 介质 |
| `mediaModel` | `effective_spec_payload->>'media_model'` | 无对应原始列 | 目前只能通过目录编辑覆盖值产生 |
| `updatedAt` | `catalog.oem_products.updated_at` | — | — |
| `isCatalog` | 常量 `true` | — | 前端据此走目录查看/编辑分支 |

## 三样本逐字段对照

`0H56617`（仅规格）、`ASP 000303AA032`（规格 + 交叉号 + 机型）、`CR 125/6`（带斜杠编号）。

| OEM NO 1 | 原始 D1 / 目录 D1 | 原始 H1 / 目录 H1 | 原始 D2 / 目录 D2 | D7 | D8 | Media | MediaModel |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `0H56617` | `97.5 mm` / `97.5` | `242.0 mm` / `242.0` | `95.0 mm` / `95.0` | `1"3/8-12UNF` | 空 | 空 | 空 |
| `ASP 000303AA032` | `432.0 mm` / `432.0` | `58.0 mm` / `58.0` | `422.0 mm` / `422.0` | 空 | 空 | 空 | 空 |
| `CR 125/6` | `95.0 mm` / `95.0` | `178.0 mm` / `178.0` | `41.0 mm` / `41.0` | 空 | 空 | 空 | 空 |

关联数据核对：

| OEM NO 1 | staging 交叉号行 | 目录交叉号行 | 交叉号品牌 | OEM NO 3 去重数 | staging 机型行 | 目录机型行 |
| --- | ---: | ---: | --- | ---: | ---: | ---: |
| `0H56617` | 0 | 1（空品牌占位行） | 空 | 0 | 0 | 0 |
| `ASP 000303AA032` | 7 | 7 | HIFI OLD NUMBER, IMPREFIL, KARCHER, MANN, SCHLICK, SF | 7 | 4 | 4 |
| `CR 125/6` | 0 | 1（空品牌占位行） | 空 | 0 | 0 | 0 |

## 全量统计（2026-10-21 只读快照）

| 指标 | 数量 |
| --- | ---: |
| `catalog.oem_products` | 48,733 |
| 无产品名称候选 | 39,357（80.8%） |
| 无规格 `spec_payload` | 39,356 |
| 含 Media | 3,622 |
| 含 MediaModel | 0 |
| 含 D7 | 843 |
| 含 D8 | 64 |
| 展示值含空格 | 47,352 |
| 展示值含斜杠 | 271 |
| 活动 MR.1 映射 | 0 |

尺寸字段覆盖与解析：

| 字段 | 非空 | 无法解析 | 原始格式样本 |
| --- | ---: | ---: | --- |
| D1 | 7,354 | 0 | `N mm` 单一格式 |
| D2 | 3,682 | 0 | `N mm` |
| D3 | 6,000 | 0 | `N mm` |
| D4 | 0 | 0 | 原始表无 D4 列 |
| H1 | 7,356 | 0 | `N mm` |
| H2 | 3,162 | 0 | `N mm` |
| H3 | 1,057 | 0 | `N mm` |
| H4 | 0 | 0 | 原始表无 H4 列 |

## 核对结论

1. **OEM NO 1 未被 OEM NO 3 冒填**：`catalog.oem_products` 中不存在“锚点表查不到、仅作为 OEM NO 3 出现”的记录（0 条）；接口直接取 `p.oem_no_1_display`，与前端列一致。
2. **OEM NO 3 为交叉号聚合值**：样本 `ASP 000303AA032` 原始 7 行、目录 7 行，去重后 7 个 NO 3，无混入 OEM NO 1。
3. **MR.1 结构性为空**：目录表无 MR.1 列、映射表 0 行，接口返回 `null` 符合当前批次约束；不可从历史 `public.products.mr_1` 回填。
4. **尺寸单位与空值**：原始值统一为 `N mm`，解析失败 0 条；但列表此前只渲染裸数值，无单位、无空值占位，已统一改为 `432 mm` / `—`。
5. **D4/H4 恒为空、MediaModel 恒为空**：原始三表无对应列，列表必须显示明确空状态，避免被误读为漏采或 0。
6. **OEM NO 1 展示值不能规范化**：47,352 条含空格、271 条含斜杠，展示层必须保留原样，规范化只用于关联键。

## 本次修正

- 新增 `frontend/src/utils/format-dimension.ts`，尺寸列统一输出 `mm` 单位与 `—` 空状态。
- `AdminProductsView.vue`：D1–D4、H1–H4 使用格式化函数；D7、D8、Media、MediaModel 增加 `—` 占位；MediaModel 空值附带原因提示。
- 后端契约测试新增字段顺序与 OEM NO 1 来源断言，防止 NO 3 回填回归。

## 复核命令

```powershell
# 后端契约
dotnet test backend/tests/SakuraFilter.Api.Tests/SakuraFilter.Api.Tests.csproj --filter "FullyQualifiedName~AdminOemCatalogEndpointsContractTests"

# 前端契约与格式化
cd frontend; npx vitest run tests/unit/admin-products-route-contract.test.ts tests/unit/format-dimension.test.ts
```

---

## 阶段 2：高级筛选字段清单（2026-10-21）

| 类别 | 字段 | 控件 | 联想/取值 | 空值与非法规约 |
| --- | --- | --- | --- | --- |
| 快速搜索 | OEM NO 1 / OEM NO 3 | `el-autocomplete` | `field=oemNo1` | 少于 2 个字母数字不发请求 |
| 文本 | MR.1 | 禁用输入 | 无 | 当前批次结构性为空，不参与查询 |
| 文本 | Product Name 1 / Product Name 2 | `el-autocomplete` | `productName1` / `productName2` | 特殊字符剥离后 LIKE |
| 文本 | OEM NO 3 | `el-autocomplete` | `oemNo3` | 同上；单独映射为 `oem3Batch` |
| 文本 | OEM Brand | `el-autocomplete` | `oemBrand` | 同上 |
| 文本 | Media / MediaModel | `el-autocomplete` | `media` / `mediaModel` | MediaModel 原始无值，联想仅来自目录编辑 |
| 文本 | Sealing Material / Efficiency | `el-autocomplete` | `sealingMaterial` / `efficiency1` | 同上 |
| 文本 | D7 / D8 | `el-autocomplete` | `d7Thread` / `d8Thread` | 螺纹/特殊尺寸原文匹配 |
| 文本 | Machine Brand / Model / Name | `el-autocomplete` | `machineBrand` / `machineModel` / `modelName` | 机型适配子查询 |
| 文本 | Engine Brand / Type | `el-autocomplete` | `engineBrand` / `engineType` | 同上 |
| 枚举 | Type | `el-select` | `air/oil/fuel/hydraulic/cabin/others` | 必须短码，空值不限 |
| 数值范围 | D1–D4、H1–H4 | `el-input-number` × 16 | 最小值/最大值，容差 1/5/10 mm | 单边输入合法；最小值 > 最大值返回 `SIZE_RANGE_INVALID`；尺寸缺失不命中 |

统一交互规约：

- 有效字符定义为字母或数字；空白、`%`、`_`、`/`、`-` 均不计入，连续 2 个以上才发请求。
- 所有联想统一 300ms debounce；同字段新请求取消旧请求，跨字段并行。
- 联想失败返回空建议，并最多 10 秒提示一次；输入框继续支持手动筛选。
- 应用筛选后高级筛选面板保持展开；取消不改变已应用条件。
- 清空同时重置条件、`catalogOemNo3`、页码，并丢弃详情返回上下文。

尺寸范围 SQL 只读验证（生产 `catalog.oem_products`，容差 5）：

| 条件 | 命中数 |
| --- | ---: |
| 仅 D1 最小值 400 | 158 |
| 仅 D1 最大值 100 | 4,744 |
| D1 90–100 | 1,307 |
| D1 缺失（不参与范围过滤） | 41,379 |

