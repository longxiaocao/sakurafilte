# 2026-12-01 生产就绪后续核查

## 范围与安全边界

- 仅进行本机只读运行态检查、官方 Quay manifest 元数据查询、远程镜像漏洞扫描和部署脚本回归。
- 未运行生产部署脚本；未重建/重启容器、修改数据库、写入对象存储、读取密钥或更改网络/Cloudflare 配置。
- 生产仍为 **NO-GO**。本工作区已有大量未提交改动；部署脚本本身会拒绝 dirty worktree，未提交或清理任何内容。

## 发现和处理

### 部署健康探针与 API 镜像不一致

- 生产 API 实际镜像的内置 Docker healthcheck 使用 `curl`，容器中有 `/usr/bin/curl`，没有 `wget`。
- `curl` 对容器内 `/health/ready` 和 `/health/live` 均返回 HTTP 200；生产 Web 本机 HTTP 返回 301、HTTPS 返回 200。
- 原部署脚本却通过 `docker exec sakura-api wget ... /health/ready` 检查，无法匹配 API 镜像运行时工具。将脚本探针改为 `curl --fail --silent --show-error http://127.0.0.1:8080/health/ready`，并在 `scripts/test-deploy-prod-scope.ps1` 加入工具一致性断言。
- 验证：`pwsh -NoProfile -File scripts/test-deploy-prod-scope.ps1` 全部断言通过；Git Bash `bash -n scripts/deploy-prod.sh` 通过；目标文件 `git diff --check` 通过。
- 此改动没有实际执行部署；它只修正未来部署脚本探针。

### Prometheus 官方镜像来源和扫描

- 2026-12-01，官方 Quay 仓库 `quay.io/prometheus/prometheus` 的不可变发布版 `v3.16.0` manifest digest 为 `sha256:9332054523223e2ddc18d8101799d54a4a8d823b030c53216f063a6c117773cd`。
- Trivy 0.76.2 本地漏洞库更新时间为 2026-11-30。远程扫描报告：`2026-12-01-prometheus-quay-v3.16.0-trivy.json`。`bin/prometheus` 与 `bin/promtool` 重复出现同一依赖漏洞：唯一 ID 为 `CVE-2026-78661`（High，`golang.org/x/net` v0.61.0，修复版本 0.62.0）、`CVE-2026-97045`（Medium）、`CVE-2026-97054`（Medium，Go stdlib）及 `GO-2026-5932`（Unknown，未维护的 OpenPGP 包）。这是 4 个唯一告警，不应按两个二进制重复计数为 8 个独立问题。
- 对照 Quay 官方 `main` manifest digest `sha256:0a0b25837bcdddc20f9468ef7cd4a3d069f12acde48320566f81cb53393d68d7` 的扫描报告为 `2026-12-01-prometheus-quay-main-trivy.json`，未发现 Go 二进制漏洞。`main` 是可变开发标签，不是版本发布候选；此结果仅说明存在值得继续验证的上游修复方向，不作为生产替换批准或兼容性证明。
- 两份原始 JSON 的 SHA-256 分别为：发布版 `2BBF7852A3BBCFFF795B3F6CC1A33540ADE8A16F489D38C1838A217A8293E17C`；`main` `551F5BDA51398DA991816B9C8B95C14C9AFF367E70D214C739CEFD8B3DFCE055`。
- Docker Hub `/v2/` 在 8 秒连接限制内超时；Quay 与 GHCR 响应 HTTP 401 认证挑战，确认 HTTPS 端点可达。没有执行 Docker pull、tag 或服务替换。

## 仍未关闭的生产门槛

- 生产 API/Web 仍未冻结为包含全部未提交改动的干净 revision 与不可变候选；当前工作树不允许直接部署。
- 候选镜像来源与完整漏洞风险处理仍待完成；Prometheus `v3.16.0` High 告警需等有版本化修复或形成经过审查的风险结论后再作决定。`main` 不可直接用于生产。
- 无独立 R2 测试桶/凭据，不能对正式 `sakurafilter-images-prod` 做读写探针；R2 直出/CDN 目标未验收。
- 生产 TLS 仍缺受信任域名证书；尚无正式域名时可继续其他工作，但不能宣称最终用户 HTTPS 已就绪。
- 备份异地副本、隔离恢复、网络策略、凭据轮换验证、Meili/API 回滚兼容和发布窗口/责任人门槛仍须逐项取证。
- CodeGraph CLI 报告的 SQLite snapshot 为 `26e9693413a686029ba1e1aa64f76984`，MCP 仍报告旧 snapshot `3e37ca601c08525b088efecad8263118` 并判 dirty hash stale。CLI 索引命令未能同步 MCP 状态；未手工编辑或清理生成索引文件。

因此本轮可继续解决部署工具缺陷和积累镜像来源/安全证据，但不能据此批准生产上线。
