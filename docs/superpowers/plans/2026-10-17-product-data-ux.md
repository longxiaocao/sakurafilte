# 产品数据基线与管理体验 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 以 OEM NO 1 为当前锚点、保持 MR1 为空，统一产品管理、筛选、字典和批量查询的可用性与数据语义。

**Architecture:** 先在后端统一数据契约和可见性规则，再在前端用共享字段元数据驱动列表/筛选/联想；批量查询状态与普通高级搜索共用结果容器。所有生产数据变更与本计划代码变更分离，生产清理只生成可回滚脚本。

**Tech Stack:** .NET 8, EF Core/Npgsql, PostgreSQL, Vue 3, TypeScript, Element Plus, Vitest, xUnit, Playwright。

**Spec:** `docs/superpowers/specs/2026-10-17-product-ux-data-baseline-design.md`

## Global Constraints

- MR1 客户尚未设计，正式数据中必须为空，不得从 OEM NO 1 派生。
- OEM NO 1 是当前业务锚点；产品列表保持一产品一行。
- 停用字典项保留后台历史查询能力，但不得进入公开目录、公开联想和默认前端展示。
- 注释、文档、Git 提交使用简体中文；不得硬编码密钥。
- 生产数据库不在本计划内直接清理，任何清理必须先备份并提供回滚。

---

### Task 1: OEM NO 1 数据导入正确性（当前执行切片）

**Files:**
- Modify: `backend/src/SakuraFilter.Etl/EtlSpreadsheetAdapter.cs` only for legacy single-sheet compatibility
- Inspect/extend: `backend/src/SakuraFilter.Etl/Staging/StagingWorkbookReader.cs`, `StagingImportService.cs`, `OemCatalogPublishService.cs`
- Test: `backend/tests/SakuraFilter.Etl.Tests/EtlSpreadsheetAdapterTests.cs`, staging reader/import/catalog tests
- Do not use as production path: `backend/src/SakuraFilter.Etl/EtlImportService.cs` legacy products/xrefs/apps importer

- [x] 为 Excel 兼容适配器增加测试：OEM NO 1 独立映射、MR1 不由锚点生成。
- [x] 修正 `EtlSpreadsheetAdapter` 的 OEM NO 1 → `oem_no_1` 映射。
- [x] 验证 ETL/API 单测与前端类型检查，确认当前变更可编译。
- [ ] 为完整三工作簿 staging → clean → catalog 发布流程增加端到端集成测试，断言规格字段合并、OEM3/机型关系不丢、MR1 无自动生成。已完成附件 dry-run 基线审计，见 `docs/audits/2026-10-17-oem-no1-import-baseline.md`。
- [ ] 在集成测试通过前，禁止将 legacy importer 的局部 OEM/MR1 修改视为可发布导入流程；先审查当前工作区 `EtlImportService.cs` 改动并隔离/撤回不完整路径。
- [ ] 仅在可连接的测试数据库执行导入验证；生产数据只读审计，不执行更新或 cutover。

### Task 2: 产品管理列表字段与多 OEM 摘要（依赖 Task 1 数据契约）

**Files:**
- Modify: `backend/src/SakuraFilter.Api/Services/AdminProductService.cs`
- Modify: `frontend/src/views/admin/AdminProductsView.vue`
- Modify: `frontend/src/api/types.ts`, `frontend/src/api/index.ts`
- Test: `backend/tests/SakuraFilter.Api.Tests/Integration/AdminProductServiceIntegrationTests.cs`, `frontend/tests/unit/admin-products.spec.ts`

- [ ] 为字段顺序、MR1 空值、OEM NO 3 摘要写失败测试。
- [ ] 运行测试确认当前 DTO/列定义不满足顺序和摘要断言。
- [ ] 后端返回一产品一行的多 OEM 摘要与展开标识；不复制产品行。
- [ ] 前端按客户顺序显示 OEM Brand、OEM NO 1、MR1、OEM NO 3、MR1、OEM2、类型、H/D 尺寸、D7/D8、Media、MediaModel。
- [ ] 运行前端单元和 API 集成测试。

### Task 3: 高级筛选联想、布局与尺寸契约

**Files:**
- Modify: `frontend/src/views/admin/AdminProductsView.vue`
- Modify: `backend/src/SakuraFilter.Core/DTOs/AdminProductSearchRequest.cs`
- Modify: `backend/src/SakuraFilter.Api/Services/AdminProductService.cs`
- Test: `frontend/tests/unit/admin-products.spec.ts`, `backend/tests/SakuraFilter.Api.Tests/Integration/AdminProductServiceIntegrationTests.cs`

- [ ] 为所有字段联想、面板保持展开、D1-D4/H1-H4/D7/D8 区间查询写失败测试。
- [ ] 运行测试确认缺失映射和缺失控件导致失败。
- [ ] 采用共享字段元数据生成控件和联想映射，输入规范化后查询有效字符。
- [ ] 补齐尺寸控件与后端参数绑定，统一 min/max 容差语义。
- [ ] 将筛选布局改为紧凑分组，应用后保持展开并显示结果反馈。
- [ ] 运行 Vitest、API 集成测试和类型检查。

### Task 4: OEM Brand/机型目录启停

**Files:**
- Modify: `backend/src/SakuraFilter.Api/Services/OemBrandDictService.cs`
- Modify: `backend/src/SakuraFilter.Api/Services/MachineDictService.cs`
- Modify: `backend/src/SakuraFilter.Api/Services/IProductDetailService.cs`
- Modify: migrations under `backend/migrations/`
- Modify: related admin dictionary views and API contracts
- Test: dictionary contract/integration tests and frontend unit tests

- [ ] 写失败测试：停用项不出现在公开目录/联想，但后台可查。
- [ ] 增加正式机型目录启用状态字段及迁移，保留历史数据。
- [ ] 统一公开详情、目录、联想过滤规则。
- [ ] 运行契约、集成和前端测试。

### Task 5: 批量查询结果容器与上下文

**Files:**
- Modify: relevant bulk-search view/component and state composable under `frontend/src/`
- Modify: `frontend/src/api/types.ts` if response contract needs grouping fields
- Test: unit and Playwright bulk-search tests

- [ ] 写失败测试：命中/未命中同屏上下分区、详情返回保留上下文、清空恢复普通筛选。
- [ ] 实现紧凑表格和页面级批量查询状态机。
- [ ] 将清空动作绑定为一次性清除输入、结果、选中详情和路由上下文。
- [ ] 运行前端单元、E2E 和视觉回归测试。

### Task 6: 全栈验证与交付

**Files:**
- Modify: docs/verification report and `.ai/decisions.md` if decisions change

- [ ] 运行后端 build/test、前端 type-check/build/unit/contract。
- [ ] 在本地容器环境运行 Playwright 关键流程。
- [ ] 生成生产数据只读审计结果和回滚说明。
- [ ] 检查 git diff、敏感信息和迁移顺序。
- [ ] 以中文提交每个已完成任务，并记录使用的工具与验证命令。
