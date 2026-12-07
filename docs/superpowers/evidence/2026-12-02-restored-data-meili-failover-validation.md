# 2026-12-02 恢复数据上的 Meilisearch 命中、降级与恢复验证

## 隔离边界

- 使用隔离网络 `sakurafilter-restore-go-20261130` 中的 API `sakurafilter-restore-api-go-20261130-r5`、Meilisearch `sakurafilter-restore-meili-go-20261130` 与 PostgreSQL `sakurafilter-restore-postgres-go-20261130`。
- API 实际连接 `sakurafilter_reindex_trial`；该数据库与 `sakurafilter_restore` 均只读核对为 `products=48,733`、`cross_references=529,491`。
- 为仅绑定 `127.0.0.1:57148` 的短生命周期 TCP 代理提供宿主机测试入口。测试结束后代理容器已移除；没有连接生产网络、生产卷或正式 R2。
- 没有读取或输出任何连接密码、JWT、环境文件内容；没有写入数据库业务数据。

## 验证步骤与结果

对 `POST /api/public/search/aggregate` 使用查询词 `filter`，每阶段均实际执行搜索并核对命中数：

| 阶段 | Readiness | Meili | 搜索命中 |
| --- | --- | --- | ---: |
| 初始 | healthy | healthy | 1,000 |
| 停止隔离 Meili 后 | degraded | unhealthy | 1,000 |
| 重启并恢复后 | healthy | healthy | 1,000 |

- 初始阶段确认真实 Meili 搜索能命中恢复数据。
- 停止 Meili 后确认 API 转为 PostgreSQL fallback，真实搜索仍有结果。
- 重启 Meili 后确认健康状态恢复，真实搜索再次有结果。
- 测试结束后再核对 Meili 容器仍运行、恢复 API healthy、两个恢复数据库计数不变、临时代理不存在。

## 结论与边界

- 关闭了此前因空 E2E 数据库导致的“Meili 正常命中 / 恢复后命中”验证盲区；此前完整浏览器回归中相应两个案例跳过的原因已被独立 API 故障注入验证覆盖。
- 本轮不是完整 Playwright 浏览器重跑，也未验证恢复栈的全部候选版本。它只验证真实目录数据上的搜索、PG 降级与 Meili 恢复链路。
- 生产状态仍为 **NO-GO**；镜像漏洞处置、Compose 来源统一、干净候选 digest、R2/TLS/网络/异地备份与回滚门槛仍未闭环。

## 工具

- CodeGraph 上下文查询；由于索引返回内容与任务不相关，按项目约定回退到精确文件读取。
- PowerShell、Git、Docker CLI（inspect/ps/exec/run/stop/start/rm）、PostgreSQL `psql` 只读查询、HTTP API（PowerShell `Invoke-RestMethod`）。
