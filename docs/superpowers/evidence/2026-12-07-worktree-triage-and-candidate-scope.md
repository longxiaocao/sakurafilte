# 2026-12-07 工作区差异分类与候选源码范围

> 目标：为尽快上线确定可追溯候选源码。不暂存、不提交、不清理任何既有改动。

## 统计

- 已修改：43 个文件，+1755 / -448 行（相对 HEAD）。
- 未跟踪：约 260 个路径，其中 244 个为 `docs/superpowers/evidence/` 证据文档（不进入镜像）。

## 分类结论

### A. 本次上线必需（进入候选镜像）

| 路径 | 归属 | 说明 |
|---|---|---|
| `backend/src/SakuraFilter.Api/Endpoints/PublicOemCatalogEndpoints.cs`（未跟踪） | 公开 OEM 目录 API | 字段白名单修复，防止 raw_payload/internalNote 泄漏 |
| `backend/migrations/050_*.sql`、`051_*.sql`（未跟踪） | 索引迁移 | OEM 目录搜索与适配查询索引 |
| `backend/src/SakuraFilter.Api/Endpoints/AdminEtlEndpoints.cs` | ETL 恢复 | 后台恢复异常捕获 + 检查点状态标记 |
| `backend/src/SakuraFilter.Etl/EtlImportService.cs` | ETL 恢复 | 仅 xrefs 支持续跑；恢复后标记 resumed |
| `backend/src/SakuraFilter.Cli/Program.cs` | 存储安全 | 移除默认凭据，缺凭据直接失败 |
| `backend/src/SakuraFilter.Search/MeiliSearchProvider.cs` | 搜索 | OEM 分隔符精确匹配归一化 |
| `frontend/src/api/{types,index}.ts` | 契约同步 | 公开目录/比较字段契约 |
| `frontend/src/composables/useCompareStore.ts`、`CompareFloatingBar.vue` | 比较功能 | 目录比较状态与悬浮栏 |
| `frontend/src/views/public/{AggregateSearchView,PublicSearchView,PublicProductView}.vue` | 公开页 | 分隔符搜索、批量/单查、详情返回 |
| `frontend/src/views/admin/AdminEtlView.vue` | 后台 ETL | 重建/恢复交互 |
| `frontend/src/components/AppHeader.vue` | 导航 | 入口调整 |
| `docker/Dockerfile.api`、`docker/Dockerfile.web` | 构建 | VCS_REF 注入 OCI revision |
| `docker/nginx.conf`、`frontend/nginx.conf` | 网关 | 308 跳转保留方法、MinIO DNS 上游 |
| `docker-compose.prod.yml`、`docker-compose.yml` | 编排 | revision 必填、Grafana 密码必填、移除临时挂载 |
| `scripts/deploy-prod.sh`、`scripts/migrate.sh`、`backend/migrations/run-migrations.sh` | 发布 | 脏树拒绝、revision 闸门、迁移幂等、健康检查改用 curl |
| `.github/workflows/docker.yml` | CI | 统一 Dockerfile 与 VCS_REF |
| `.dockerignore`、`frontend/.dockerignore`、`.gitignore` | 构建卫生 | 排除证据/临时文件 |

### B. 测试与证据（不进入镜像，但需随候选保留以供复核）

- `backend/tests/**`：集成测试基类、公开目录契约/集成测试、CLI 凭据测试、ETL 暂停测试。
- `frontend/tests/{unit,contract,e2e}/`：契约、分页、目录比较、浏览器返回、隔离 E2E。
- `docs/superpowers/evidence/**`：安全扫描、运行基线、隔离验证、回滚演练证据。
- `docs/superpowers/plans/{2026-11-15...,2026-11-28...}`：上线计划与执行清单。
- `scripts/test-*.ps1`：只读/隔离验证脚本（密码守卫、端口绑定、Nginx DNS、部署范围）。

### C. 需产品/授权确认（不擅自处理）

- `.env.prod` 及 `*.bak`：生产凭据文件，禁止读取、输出、提交或覆盖。
- 生产容器、数据库、R2 桶、Cloudflare 设置、网络策略：未经窗口与回滚授权不得变更。
- 提交到 `master`：当前分支为保护分支，须由用户明确授权或指定发布分支；候选镜像构建不依赖提交。

## 候选范围判定

镜像构建采用当前工作区源码（含未跟踪 A 类文件），不执行 `git add`/`commit`。镜像 revision 标签将记录构建时源码摘要与工作树状态，避免伪造为某个已提交 SHA。最终发布仍需将 A+B 类以明确 revision 提交，因 `deploy-prod.sh` 已硬性拒绝脏树发布。
