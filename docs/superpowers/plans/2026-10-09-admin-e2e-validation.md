# 后台 E2E 验证实施计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 在不修改生产数据的前提下，闭环后台真实鉴权、管理页面和关键只读流程的验证。

**Architecture:** 先确认生产健康和测试地址，再使用独立本地/测试服务执行后台浏览器测试。生产环境只运行只读 smoke；需要写入的用户、字典、ETL 和图片测试仅允许对测试数据库执行。

**Tech Stack:** .NET 8, PostgreSQL, Vue 3, Vite, Playwright, PowerShell。

**Spec:** `AGENTS.md` 与 `方案梳理.md`。

## Global Constraints

- 不连接或写入生产数据库。
- 不修改 `F:\sakurafilter-perf`。
- 生产服务不重启。
- 测试账号和密码通过环境变量提供，不写入代码。
- 测试结束清理临时进程和临时数据库容器。

---

### Task 1: 验证测试环境入口

**Files:**
- Read: `frontend/playwright.config.ts`
- Read: `frontend/tests/e2e/helpers/auth.ts`

- [x] **Step 1: 检查服务状态和测试配置**

```powershell
Get-NetTCPConnection -LocalPort 5148,5175 -ErrorAction SilentlyContinue
rg -n "BASE_URL|INITIAL_ADMIN_PASSWORD|ADMIN_TOKEN" frontend/playwright.config.ts frontend/tests/e2e
```

- [x] **Step 2: 验证健康接口和前端入口**

```powershell
Invoke-WebRequest -UseBasicParsing -SkipCertificateCheck https://localhost/health/ready
Invoke-WebRequest -UseBasicParsing -SkipCertificateCheck https://localhost/seo/SH56212
```

- [x] **Step 3: 记录阻塞原因**

若 `5175` 未启动或测试账号登录返回 401，则标记为环境阻塞，不修改生产账号或数据库。

### Task 2: 生产只读后台 smoke

**Files:**
- Read: `frontend/tests/e2e/admin-oem-catalog.spec.ts`
- Read: `frontend/tests/e2e/deep-flow.spec.ts`

- [x] **Step 1: 使用现有 JWT 或只读测试 token 访问后台页面**

```powershell
$env:BASE_URL='https://localhost'
$env:ENABLE_CROSS_BROWSER='1'
npx playwright test tests/e2e/admin-oem-catalog.spec.ts --reporter=line
```

- [x] **Step 2: 验证只读 API 状态码**

```powershell
Invoke-WebRequest -UseBasicParsing -SkipCertificateCheck https://localhost/health/ready
Invoke-WebRequest -UseBasicParsing -SkipCertificateCheck https://localhost/seo/SH56212
```

- [x] **Step 3: 不执行生产写操作**

任何创建、更新、删除、ETL、图片上传测试不得指向 `https://localhost`。

### Task 3: 独立测试服务后台 E2E

当前阻塞：工作区没有可安全使用的独立测试数据库。现有 Docker 环境同时包含生产 `sakura-*` 服务和压力测试 `sakurafilter-perf-*` 服务；根据约束不能对后者或生产库执行写入。`start-dev.ps1` 会启动后端到已被现有服务占用的 5148 端口，因此本轮不启动它，也不运行会写入数据库的后台 E2E。

**Files:**
- Read: `docker-compose.yml`
- Read: `docker-compose.prod.yml`
- Read: `frontend/tests/e2e/admin-*.spec.ts`

- [ ] **Step 1: 启动本地测试服务**

```powershell
$env:INITIAL_ADMIN_PASSWORD='Admin@2026'
.\start-dev.ps1
```

- [ ] **Step 2: 等待服务健康**

```powershell
Invoke-WebRequest -UseBasicParsing http://localhost:5148/health/ready
Invoke-WebRequest -UseBasicParsing http://localhost:5175
```

- [ ] **Step 3: 执行后台只读与写入测试**

```powershell
$env:BASE_URL='http://localhost:5175'
npx playwright test tests/e2e/admin-products-flow.spec.ts tests/e2e/admin-aux-pages.spec.ts tests/e2e/admin-dict-crud.spec.ts --reporter=line
```

- [ ] **Step 4: 执行鉴权和并发控制测试**

```powershell
npx playwright test tests/e2e/real-auth-security.spec.ts tests/e2e/real-optimistic-lock.spec.ts --reporter=line
```

- [ ] **Step 5: 停止临时服务并确认生产仍健康**

```powershell
.\kill_stuck.ps1
Invoke-WebRequest -UseBasicParsing -SkipCertificateCheck https://localhost/health/ready
```

### Task 4: 收尾判定

- [ ] **Step 1: 汇总通过项、环境阻塞项和代码缺陷**
- [ ] **Step 2: 仅对可复现代码缺陷创建修复任务**
- [ ] **Step 3: 执行 `git diff --check` 与 `git status --short`**
- [ ] **Step 4: 中文提交验证相关代码变更**
