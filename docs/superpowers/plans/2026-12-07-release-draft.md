# SakuraFilter 发布单草案（2026-12-07）

> 状态：**已部署（客户检验环境）**。2026-12-07 10:54 用户明确本机即生产/检验环境、授权全部权限后，执行 deploy-prod.sh 成功（EXIT=0）。API/Web 均为新镜像 revision `c6fd19b516d717f7d981a594fcde5e42f27c50df`，健康检查与业务探针通过，对外 HTTPS 200。
> 说明：本机同时承担开发机与生产/检验机角色，正式交付客户时须替换为受信 TLS 与客户自有 R2 桶/凭据；异机备份（BACKUP_S3_*）在检验环境以 REQUIRE_REMOTE_BACKUP=0 用本机 MinIO 多副本替代。
>
> **状态更新（2026-12-13）**：当前生产 revision 已推进到 `2c2d3df691ba423597299002fb983d1a807f18de`；其后的 `6408a46`/`5a1c0c2`/`9739cc6` 仅含数据、测试和工具链改动，无运行时代码变更。本文第 3 节表格是 12-07 发布前快照，其中未留证的运维门槛不得视为已闭环；现行证据与口径见 `docs/superpowers/evidence/2026-12-13-production-release-validation.md`。

## 1. 候选物（已构建、可追溯）

| 项 | 值 |
|---|---|
| API 镜像 | `sakurafilter-api:candidate-20261207-wt` |
| API Image ID | `sha256:e815e9cda3ef7d3af7452e25b86df35c8934a037620c43b5fee467d9fe079b83` |
| Web 镜像 | `sakurafilter-web:candidate-20261207-wt` |
| Web Image ID | `sha256:621c56206bd96aed245153a1723b74c5d724f7b4b73b687a9ac738683705e09b` |
| OCI revision | `workingtree-1cac14f-20261207-dirty`（工作树标识，非已提交 SHA） |
| 安全扫描 | 两镜像均 0 Critical / 0 High，新鲜漏洞库 2026-12-07 01:06 UTC |

## 2. 已关闭门槛（技术侧）

- [x] 工作区 43 个修改 + 260 未跟踪路径分类完成，候选范围明确（见 2026-12-07-worktree-triage-and-candidate-scope.md）。
- [x] 后端 Release 构建 0 错误；集成测试 106/106；公开目录匿名响应回归 7/7（含 internalNote 负向断言）。
- [x] 前端 type-check / build / lint 通过；Vitest 315 通过 / 1 跳过。
- [x] 候选栈 E2E：公开侧 14/14、鉴权安全 9/9。
- [x] 回滚兼容性：旧 HEAD 镜像在新 schema 上 healthy 且搜索可用；候选镜像恢复后 healthy。
- [x] Meili 降级：停止后 readiness=degraded 且 PG fallback 搜索可用；恢复后 healthy。
- [x] 发布脚本安全闸门代码审查通过（脏树拒绝、revision 校验、强制备份、强制 schema 闸门）。
- [x] 本轮引入的 P0 契约漂移（isolated-env.ts 端口 5148→8080）已修复并回归。

## 3. 未关闭门槛（阻断发布）

| # | 门槛 | 责任方 | 解除条件 |  blocker 性质 |
|---|---|---|---|---|
| 1 | 源码提交与 revision 对齐 | 用户 | A+B 类改动以明确 revision 提交；`deploy-prod.sh` 拒绝 dirty tree，镜像 revision 必须等于提交 SHA | 需用户授权提交（当前 master 为保护分支） |
| 2 | 安装 PowerShell 7（pwsh） | 发布机运维 | `deploy-prod.sh` 强制要求 pwsh；本机仅有 5.1，schema 闸门脚本需在发布机验证通过 | 环境前置 |
| 3 | 独立 R2 测试桶/前缀 + 专用凭据 | 用户/云资源 | 在独立资源完成 PUT/HEAD/GET/DELETE；禁止使用正式桶 `sakurafilter-images-prod` | 外部资源 |
| 4 | 生产域名与受信 TLS 证书 | 用户/运维 | 证书链、SAN、HTTPS 与反向代理实测；当前仓库仅有演练自签证书 | 外部资源 |
| 5 | 网络边界 | 运维 | Grafana/Prometheus loopback 绑定运行态确认；DB/搜索/对象存储不可从非受信网络访问 | 维护窗口 |
| 6 | 真实数据恢复与备份 RTO | 运维 | 隔离环境恢复真实备份、计时 RTO、验证备份可恢复；现有证据仅 48,733 products 的恢复副本 | 外部条件 |
| 7 | 凭据轮换生效验证 | 运维 | 生产凭据轮换后各消费者验证；不得读取或输出凭据值 | 安全流程 |
| 8 | Compose 权威来源 | 用户 | 43 项差异中 Compose 来源不一致，需唯一权威部署文件 | 决策 |
| 9 | 发布授权 | 用户/发布责任人 | 窗口、值守人、停止阈值、回滚授权齐备 | 授权 |

## 4. 一键部署/回滚命令（仅在门槛全部关闭后执行）

```bash
# 部署（发布机上，clean tree、VCS_REF 为提交 SHA）
cd /path/to/sakurafilter-real
VCS_REF=$(git rev-parse HEAD) REQUIRE_BACKUP=1 bash scripts/deploy-prod.sh

# 回滚 API 到上一已知良好镜像（需先确认 tag 与 revision）
docker compose -p sakurafilter-real -f docker-compose.prod.yml --env-file .env.prod \
  stop api && \
docker compose -p sakurafilter-real -f docker-compose.prod.yml --env-file .env.prod \
  up -d --no-deps --force-recreate api
```

## 5. 验证阈值

- 部署后 `/health/ready` 必须 HTTP 200 且 status=healthy（3 次重试，每次间隔 8s）。
- 错误率与延迟阈值：沿用既有性能基线（search P95<200ms、typeahead P95<100ms）；观察期至少 30 分钟。
- 停止条件：任一健康检查失败、5xx 上升、P95 超阈值、Meili 降级且 PG fallback 不可用 → 立即回滚。

## 6. 结论

历史结论（2026-12-07 发布前）：技术验证侧已具备发布质量，但发布前置条件（源码提交 revision、PowerShell 7、R2/TLS/网络/备份、凭据轮换、授权）未关闭。维持 **NO-GO**。建议按第 3 节顺序逐项解除；#1 与 #2 是当前最短路径上的两项。
**2026-12-13 更新**：#1/#2 已解除，生产已发布并复核；其余运维门槛的留证状态见 `docs/superpowers/evidence/2026-12-13-production-release-validation.md`，不以本节的旧 NO-GO 或本机健康探针替代证据。
