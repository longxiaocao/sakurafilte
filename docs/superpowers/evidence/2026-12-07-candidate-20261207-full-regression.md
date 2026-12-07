# 2026-12-07 候选镜像 20261207-wt 隔离回归与回滚演练

> 目标：在完全隔离环境验证可追溯候选的构建、安全、功能、回滚与降级路径。全程未连接生产容器、数据库、R2 或 Cloudflare。

## 1. 候选镜像与 revision

| 服务 | 镜像 | Image ID | OCI revision |
|---|---|---|---|
| API | `sakurafilter-api:candidate-20261207-wt` | `sha256:e815e9cda3ef7d3af7452e25b86df35c8934a037620c43b5fee467d9fe079b83` | `workingtree-1cac14f-20261207-dirty` |
| Web | `sakurafilter-web:candidate-20261207-wt` | `sha256:621c56206bd96aed245153a1723b74c5d724f7b4b73b687a9ac738683705e09b` | `workingtree-1cac14f-20261207-dirty` |

- revision 使用工作树标识而非伪造的已提交 SHA；当前工作区为 dirty tree，`scripts/deploy-prod.sh` 会拒绝发布。
- 构建基于当前工作区源码（含 A 类必需改动，见 `2026-12-07-worktree-triage-and-candidate-scope.md`）。

## 2. 安全扫描

- Trivy 0.76.2，漏洞库更新于 `2026-12-07 01:06:13 UTC`（新鲜库）。
- API 候选：**0 Critical / 0 High**（68 Medium / 5 Low Ubuntu 包级 finding）。
- Web 候选：**0 Critical / 0 High**，无漏洞条目。
- 报告：`2026-12-07-trivy-api-candidate-20261207-wt.json`、`2026-12-07-trivy-web-candidate-20261207-wt.json`。

## 3. 隔离栈

- 项目名 `sakurafilter-cand-20261207`，数据库 `sakurafilter_candidate_20261207`，独立卷与端口（backend 56158、web 58100/58101、PG 56452、Meili 57730、MinIO 59030/59031、Grafana 53020）。
- 覆盖层 `scripts/compose-candidate-20261207.overlay.yml`：修正 dev/e2e compose 中 backend 健康检查端口（5148→8080）、补齐 Web TLS 证书挂载（生产 compose 已正确挂载）、补齐 API 网络别名 `api`（候选 nginx 上游硬编码 `api:8080`）。三项均为复刻生产配置，非候选镜像缺陷。
- 迁移：EF 16 个 + SQL 41 个（含 050/051）全部成功，fixture 目录产品 2 行。

## 4. 验证结果

| 项目 | 结果 |
|---|---|
| 后端 Release 构建 | 0 错误（12 个既存警告） |
| 后端非集成测试 | 838 通过 / 5 跳过（用户上轮结果，本轮未改后端代码） |
| 后端集成测试 | **106/106 通过，0 跳过**，14m53s（临时隔离库 `sakurafilter_int_tests`） |
| 公开 OEM 目录集成 | 7/7 通过，含 `internalNote` 负向断言；夹具清理后目录产品 0 |
| 前端 type-check / build / lint | 通过 |
| 前端 Vitest 单元 + 契约 | 315 通过 / 1 跳过（30 文件） |
| 候选栈 API 健康 | `/health/ready` HTTP 200 |
| 候选栈公开 E2E | **14/14 通过**（搜索、详情返回、目录比较、窄屏、批量查询、机型联动） |
| 候选栈鉴权安全 E2E | **9/9 通过**（401/403/404 不泄露堆栈、cursor 篡改、JWT refresh） |

## 5. 回滚与降级演练

- **旧镜像兼容性**：将 backend 临时切换为干净旧 HEAD 镜像 `candidate-clean-59436475a081-20261121`（revision `59436475a081...`），在新迁移后的 schema 上 healthy，聚合搜索接口正常响应。随后恢复候选镜像，健康。
- **Meili 降级**：停止隔离 Meili 后 `/health/ready` 返回 `degraded`（postgres healthy / meili unhealthy / fallback healthy / backgroundServices healthy），搜索接口仍可用；恢复 Meili 后状态回正 `healthy`。
- 使用覆盖层 `scripts/compose-candidate-20261207-rollback.yml`；全程只替换容器镜像，未改数据、卷或生产资源。

## 6. 本轮发现并修复的缺陷

- **P0（本次改动引入）**：`frontend/tests/e2e/helpers/isolated-env.ts` 硬编码只检查 `5148/tcp` 端口映射，而新 Dockerfile.api 监听 8080，导致所有写入型 E2E 被安全闸门误阻。已改为同时接受 `8080/tcp` 与 `5148/tcp`，保持 loopback、端口映射一致性、网络别名、数据库一致性等全部安全检查强度不变。修复后鉴权安全 E2E 9/9 通过。
- **P2（编排，非生产）**：dev/e2e compose 健康检查端口、Web TLS 证书挂载、API 网络别名与候选 nginx 不一致；生产 compose 均已正确配置，仅隔离覆盖层需补齐。

## 7. 边界与限制

- 本轮没有连接生产数据库/容器/R2/Cloudflare，没有读取或输出任何凭据值，没有提交或清理工作区改动。
- 这不是生产切换演练：未验证生产网络、生产卷、真实数据规模恢复、生产 Compose 的唯一权威来源。
- 候选 revision 为工作树标识；`deploy-prod.sh` 要求 clean tree 与提交后 SHA，发布前必须解决该矛盾。
- 生产状态仍为 **NO-GO**，外部门槛见发布单草案。
