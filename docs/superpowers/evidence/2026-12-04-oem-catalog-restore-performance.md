# 2026-12-04 OEM 目录隔离恢复副本查询验收

## 范围与隔离边界

- 目标仅为 `sakurafilter-restore-api-go-20261130-r5`，镜像标签为 `sakurafilter-api:candidate-go-20261130-r5`；OCI revision 标签为 `1cac14f52a3baa598345ea8df7562332c37742e6`。
- API 与 `sakurafilter-restore-postgres-go-20261130` 位于隔离网络 `sakurafilter-restore-go-20261130`；没有请求生产 API、生产数据库、R2，也没有改动容器、数据库、源码或配置。
- 所有请求串行执行，无管理员登录、JWT 或写操作。

## 结果

- 搜索兼容矩阵每组 20 次：`4448401`/连字符/空格变体服务端计时 P95 65 ms；`SL5678` 变体 57 ms；宽泛 OEM 品牌 `MANN` 变体 118 ms；OEM Brand 字段过滤重复请求 P95 239 ms。四组返回的首条产品键和总数均一致，未超过测试脚本默认的 500 ms 服务端计时阈值。
- OEM Brand 联想 `field=oem-brand&q=mann` 串行 20 次：HTTP 均为 200；容器内 curl 计时 min 16.0 ms、median 17.4 ms、P95 21.2 ms、max 34.2 ms。
- `q=mann` 分页：第 1/2 页各 10 条，总数均为 7,587，页面间没有重复产品键；API 返回的服务端计时分别为 127/309 ms。

## 解释与限制

- 500 ms 是当前验收脚本内的阈值；产品计划未定义独立的正式性能 SLA。样本为本机隔离恢复容器的短时串行测量，不含浏览器渲染、外部网络、并发负载或冷启动，不可外推为生产容量/P95 保证。
- API 镜像带有 Git revision 标签，但该标签本身不能证明构建时没有工作区未提交差异；此结果只绑定本次实际运行镜像标签/隔离栈，不构成干净 revision 与不可变 digest 候选证明。
- 早先一次 10 轮脚本运行在工具等待窗口内未收集到品牌字段阶段的最终输出；随后完整 5 轮及 20 轮运行均以退出码 0 结束。本报告只采用完整 20 轮结果。

## 工具

- CodeGraph context（无有效差异输入，按规则回退到精确文件读取）。
- PowerShell、Git、Docker CLI；隔离恢复 API 内 `curl`；PostgreSQL 查询计划与计时依据前一轮隔离恢复库验收记录。
