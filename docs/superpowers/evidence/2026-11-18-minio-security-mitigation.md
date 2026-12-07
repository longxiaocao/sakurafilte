# MinIO 风险复核与公开图片代理收窄

## 扫描基线

- Trivy 0.76.2，漏洞库 v2：UpdatedAt `2026-11-17T19:04:24Z`，NextUpdate `2026-11-18T19:04:24Z`；扫描时间为 `2026-11-18 10:50 +08:00`，仍在有效期内。
- 正式容器实际镜像 `minio/minio:latest`，digest `sha256:14cea493d9a34af32f524e538b8346cf79f3321eff8e708c1e2960462bd8936e`：7 个唯一 Critical、72 个唯一 High。完整报告：`trivy-minio-latest-20261118-fresh.json`。
- 候选 Grafana `13.3.1` digest `sha256:0615ec4fbd4072004b7d86b46ded63013a74b7d6eb1119273dd89e8fa25c13cf`：0 Critical、7 High。报告：`trivy-grafana-13.3.1-20261118-fresh.json`。
- 候选 Prometheus `3.16.0` digest `sha256:e04987641b57704f408e31f6373ba4138ecf27cb4a165d24aabb6c38fddd0f06`：0 Critical、1 High（CVE-2026-78661，位于 prometheus/promtool 的 `golang.org/x/net v0.61.0`，修复版 0.62.0）。报告：`trivy-prometheus-3.16.0-20261118-fresh.json`。

## 2026-11-18 运行态补充核验

- 重新核对三份扫描 JSON 的 `Metadata.ImageID` 与 Docker 镜像/运行容器：MinIO 报告和运行态均为 `sha256:14cea493d9a34af32f524e538b8346cf79f3321eff8e708c1e2960462bd8936e`，报告生成时间为本地 `2026-11-18 10:52:40`。按报告条目计数会因同一 CVE 出现在多个二进制/target 而得到 9 Critical/129 High；按唯一 CVE 去重为 7 Critical/72 High。Grafana 与 Prometheus 唯一 CVE 数分别为 0/7 和 0/1，与本文件的基线一致。
- 名为 `sakura-candidate-minio-secfix-20261117` 的容器及同名本地镜像也解析到该 MinIO digest；它不是经修复的 MinIO 安全候选，不能用于关闭漏洞项。
- 在运行中的 `sakura-minio` 容器内使用临时 `mc` 配置只读查询 `identity_openid` 与 `identity_ldap`，两者 `enable` 均为关闭。查询未输出凭据或配置值；本次创建的两个 `/dev/shm/codex-minio-*` 临时目录均已按精确路径删除。该结果排除了这两类认证扩展处于启用状态，但不等同于 MinIO 核心 CVE 已不适用。
- 运行时 `Storage__Provider` 明确为 `r2`，后端服务注册据此将 `IObjectStorage` 指向 Cloudflare R2；API 并非通过 MinIO 作为当前主存储。MinIO 容器没有宿主机发布端口，但 Nginx 仍配置旧 `/media/` 到 MinIO 的兼容代理，且只读统计显示 MinIO `sakurafilter` bucket 仍有 3 个对象；后台连通性测试端点也可按用户提交的配置直接测试 MinIO。因此不能直接停止或删除 MinIO。Nginx 收窄配置尚未 reload，运行态公开路径限制仍待验证。
- 只读查询 GitHub API 确认 `minio/minio` 仓库已归档；最新公开 release 仍为 `RELEASE.2025-10-15T17-29-55Z`。现阶段没有经验证的上游修复版本或独立修复镜像，不能通过重新拉取 `latest` 消除此项。
- 运行态配置来源核验确认根目录 `.env.prod` 被当前生产 Compose 使用；不显示任何值地比较后，其非空配置与运行中 API、PostgreSQL、MinIO、Grafana 的环境变量均一致（API 30 项、PostgreSQL 4 项、MinIO 2 项、Grafana 3 项）。此前一次诊断命令意外将 Compose 展开的配置写入命令输出，因此这份文件中的生产凭据按已暴露处理。涉及凭据值未写入本文件或其他证据文件；在所有相关凭据完成轮换并验证新值生效前，生产保持 **NO-GO**。本轮未编辑 `.env.prod`、未轮换凭据、未重建服务。

## 上游版本与适用性

- 只读查询上游 GitHub releases：Grafana 最新正式版为 `v13.3.1`，Prometheus 为 `v3.16.0`，MinIO 仓库最新 release 为 `RELEASE.2025-10-15T17-29-55Z`。Meilisearch 最新正式版为 `v1.57.0`。
- Trivy 对 MinIO 当前二进制报告 CVE-2026-33322、CVE-2026-33419 等 Critical。其描述提到修复版 `RELEASE.2026-03-17T21-25-16Z`，但该 tag/release 在公开 `minio/minio` GitHub API 均返回 404；CVE-2026-33419 描述又具体指向 MinIO AIStor 的 LDAP STS。公开 Docker Hub tag 查询超时，因此尚不能据此断言修复镜像可公开获取或这些 AIStor 项目与当前开源镜像完全适用。需要进一步取得可复核的供应商适用性说明/固定镜像，不能忽略扫描结果。
- 当前 Compose 仅配置 MinIO 静态 root 凭据，没有声明 OIDC/LDAP 环境配置；运行态查询也确认两者关闭。MinIO 不承载 API 的当前主存储（当前 provider 为 R2），但仍承担旧图片兼容代理及管理测试用途，且 bucket 非空。故不停止 MinIO，也不宣称其 Critical 已缓解。

## 已实施的候选暴露面收窄

- `docker/nginx.conf` 仅将 `/media/sakurafilter/` 转发到 MinIO 对应 bucket，并仅允许 GET/HEAD；其他 `/media/` 路径返回 404。正常匿名图片读取路径保持不变，公开代理不再接受写方法或访问 MinIO 根路径/其他 bucket。
- 现有 Web 容器对该只读挂载配置执行 `nginx -t`，语法验证通过；检查了 `nginx -T` 中加载的目标 location。未 reload/restart 容器，因此当前运行 worker 仍使用旧配置，尚未完成运行态验证。
- Grafana 3100 和 Prometheus 9090 的目标 Compose 绑定已收紧至 `127.0.0.1`，但当前运行容器仍为旧全接口绑定，尚未在发布窗口应用。

## 结论补充

- 本轮没有找到新的可用 MinIO 修复镜像；此前标记为 `secfix` 的本地候选与生产使用同一 digest。继续使用 MinIO 需有可复核的 CVE 适用性/缓解审查，或完成旧对象迁移及代理替代验证；仅关闭 OIDC/LDAP 不足以判定其 Critical 可接受。
- 已确认生产凭据文件是当前活动配置来源且本次诊断输出曾暴露展开值。凭据轮换是独立于 MinIO 漏洞审查的上线硬门槛；必须更换凭据并逐服务验证新凭据生效后才可恢复 GO 评审。

## 结论

候选配置缩小了公开 MinIO 接口和监控端口暴露面，但 R2 配置仍使用已暴露的活动凭据，MinIO 兼容路径及 Nginx 运行态配置尚未切换；Grafana/Prometheus/MinIO 的剩余安全发现与适用性仍需完成审查。生产继续 **NO-GO**。
