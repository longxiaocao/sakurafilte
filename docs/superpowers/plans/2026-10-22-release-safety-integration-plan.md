# 发布安全与集成验证 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task with verification checkpoints.

**Goal:** 收紧生产发布来源、提供不会误连生产库的 PG 集成测试入口，并刷新 CodeGraph 使后续审查基于当前 HEAD。

**Architecture:** 发布脚本在拉取前校验工作树、分支和目标提交，使用 fast-forward-only 更新；集成测试由独立 PowerShell 入口接收专用连接串并拒绝生产数据库名；CodeGraph 使用当前工作区重新索引后，通过状态和上下文查询验证 HEAD 一致。

**Tech Stack:** Bash, PowerShell, .NET 8, xUnit, Docker Compose, CodeGraph MCP。

**Spec:** 本轮用户已批准的“发布脚本安全边界 + 独立 PG 集成测试入口 + CodeGraph 刷新”设计。

## Global Constraints

- 不连接、不修改生产数据库；集成测试连接串必须明确指向 `sakurafilter_int_tests`。
- 不删除 Docker 卷，不执行裸 `docker compose up`。
- 注释、文档和提交信息使用简体中文。
- 生产发布继续使用固定 Compose 项目名和 `--no-deps`。

---

### Task 1: 收紧生产发布脚本

**Files:**
- Modify: `scripts/deploy-prod.sh`
- Test: `scripts/deploy-prod.sh`（bash 语法与安全守卫静态验证）

- [x] **Step 1: 添加发布分支和工作树守卫**
  - 增加 `DEPLOY_BRANCH`（默认 `master`）和 `ALLOW_DIRTY_DEPLOY=0`。
  - 在 `git fetch` 前拒绝 detached HEAD、非目标分支和未提交改动。
  - 将 `git pull origin master` 改为 `git pull --ff-only origin "$DEPLOY_BRANCH"`。
- [x] **Step 2: 验证脚本语法与守卫文本**
  - 运行 `bash -n scripts/deploy-prod.sh`。
  - 使用 `rg` 确认存在 `--ff-only`、`DEPLOY_BRANCH`、`--no-deps`，且不存在裸 `git pull origin master`。
- [x] **Step 3: 提交**
  - `git add scripts/deploy-prod.sh`
  - `git commit -m "fix: 收紧生产发布分支与工作树守卫"`

### Task 2: 建立安全的 PG 集成测试入口

**Files:**
- Create: `scripts/test-integration.ps1`
- Modify: `README.md`

- [x] **Step 1: 编写入口**
  - 参数 `-ConnectionString` 必填，或读取环境变量 `PG_TEST_CONNECTION_STRING`。
  - 拒绝缺少 `Database=sakurafilter_int_tests` 的连接串；拒绝出现生产数据库名 `Database=sakurafilter`。
  - 设置进程级 `PG_TEST_CONNECTION_STRING` 后执行 API 集成测试和 ETL 集成测试，保留退出码。
- [x] **Step 2: 验证安全拒绝路径**
  - 使用生产库名调用脚本，必须非 0 退出且不执行 dotnet test。
  - 使用缺失参数调用脚本，必须非 0 退出并输出使用说明。
- [x] **Step 3: 更新文档并提交**
  - 在 README 的测试章节添加 Windows 命令示例，明确只允许独立测试库。
  - `git add scripts/test-integration.ps1 README.md`
  - `git commit -m "test: 增加隔离 PostgreSQL 集成测试入口"`

### Task 3: 刷新并验证 CodeGraph

**Files:**
- Modify: `.ai/index.md`（仅当索引工具产生同步元数据时）

- [x] **Step 1: 使用 CodeGraph 当前工作区刷新索引**
  - 对 `F:\sakurafilter-real` 执行 CodeGraph 的索引/自动刷新流程。
- [x] **Step 2: 验证 HEAD 一致**
  - 查询状态，确认索引快照不再落后于当前 HEAD。
  - 查询发布脚本、集成测试入口和 R2 图片服务，确认能返回当前文件证据。
- [x] **Step 3: 如有索引元数据变更，单独提交**
  - 只提交工具生成的索引元数据，不提交缓存、密钥或构建产物。

### Task 4: 全量验证

- [x] `dotnet build backend/SakuraFilter.sln --no-restore`
- [x] `dotnet test backend/tests/SakuraFilter.Api.Tests/SakuraFilter.Api.Tests.csproj --no-build --filter "Category!=Integration"`
- [x] `frontend`: `npm run type-check`, `npm run lint`, `npm run build`, `npx vitest run tests/unit/ tests/contract/`
- [x] `git diff --check` 与 `git status --short`
- [x] 使用独立压力测试 PostgreSQL 容器中的 `sakurafilter_int_tests` 运行 `scripts/test-integration.ps1`；API 集成测试 59 项通过，ETL 集成测试 1 项通过。未连接生产数据库。
- [x] 为 ETL staging 导入增加真实 PostgreSQL 集成覆盖：三源表原始行写入、OEM NO 1 锚点计数、车型重复去重、空 OEM 行问题记录和批次完成状态。
