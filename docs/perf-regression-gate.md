# Perf Regression 门控口径说明（单机自托管 runner）

> 更新时间：2026-12-07
> 关联：`.github/workflows/perf-regression.yml`、`spike-test/perf_regression.py`、`docker-compose.perf.yml`

本文回答一个常被反复提出的问题：**"百万行数据以前测过了，还有必要继续测吗？"**

---

## 一、结论（先说答案）

**当前不必重跑百万行，但原来的百万行结论已经作废，需要在文档中标注失效原因。**

理由分三层：

| 层面 | 判断 | 依据 |
|---|---|---|
| **代码路径** | 百万行报告的**失败根因已被修复**，原结论不再适用于当前代码 | 报告列出的 P0 是「缩减 Meili 文档体积」；该修复已落地（`MeiliSearchProvider` 注释「① P0 缩索引：Meili 索引体已移出 oem_list/machine_list 嵌套数组（27GB 主因）」），检索后按 `mr_1` 从 PG 批量回填 |
| **数据规模** | perf 栈当前 22,229 products，**与生产实际 48,733 同量级**，门控有效性成立 | 生产库实测 `products=48,733 / xrefs=529,491 / apps=709,823`；perf 栈为同一套 schema、同一批数据结构 |
| **资源可行性** | 本机 Docker VM 仅 23.4GB 内存，**百万行索引物理上放不下**，重跑只会得到与 2026-08 相同的环境性失败 | 48,733 文档 → 索引 0.95GB（20.5KB/doc），线性外推 1M ≈ **19.5GB**，叠加 PG/后端/生产栈后超出 VM 内存 → 索引无法常驻 → 退化为磁盘 I/O 瓶颈 |

**一句话**：百万行测试的**结论已过期**（根因已修），但**在本机重跑无法产生有效的新结论**（资源不够）。当前应以"与生产同量级 + 每日自动回归"为主，百万行留待有独立性能机时再做。

---

## 二、2026-08 百万行结论为何作废

原始报告：`spike-test/PERFORMANCE_REPORT_1M.md`（2026-08-15，perf 仓库）。

原结论（**已不适用于当前代码**）：

| 路径 | c1 | c10 | c50 | c100 | 原判定 |
|---|---|---|---|---|---|
| 前台搜索（Meili） | 53ms ✅ | 117ms ✅ | 482ms ❌ | 855ms ❌ | 高并发不达标 |
| Typeahead | — | 44ms ✅ | — | — | 达标 |
| Admin 搜索（PG） | ~1.1s ❌ | — | — | — | 已由迁移 022 修复至 5–25ms |

原失败根因与处置：

1. **根因**：Meili `products` 索引 25.4–27.3GB > Docker VM 25.1GB 内存 → 索引无法常驻 → 高并发受磁盘 I/O 限制。
2. **报告给出的 P0 修复**：
   - P0-1 缩减 Meili 文档体积（移出 `oem_list`/`machine_list`，改检索后从 PG 回填）→ **已实现**；
   - P0-2 给 Meili 预留内存 / 主机扩到 64GB+ → **未做**（本机 47.9GB 物理、23.4GB VM，仍不足）。
3. **P0-1 落地后的效果**（当前生产实测）：48,733 文档索引仅 **0.95GB**（20.5KB/doc），较瘦身前按同比例外推的约 10GB 级大幅下降，说明缩索引确实生效。

⚠️ 因此：**"c50/c100 必然不达标"是基于旧索引结构的结论，不能直接套用到瘦身后的新结构**。新结构下高并发表现需要实测——而这正是本门控每天在做的事。

---

## 三、当前门控的实际保护力

`spike-test/perf_regression.py` 红线：搜索 P95 < 200ms、typeahead P95 < 100ms。

CI run `47769414382`（2026-12-07）实测：

| 档位 | P95 | 红线 | 预算占用 |
|---|---|---|---|
| search c1 | 39.0ms | 200ms | 20% |
| search c10 | 39.3ms | 200ms | 20% |
| search c50 | 118.8ms | 200ms | 59% |
| search c100 | **158.8ms** | 200ms | **79%** |
| typeahead ×8 | 15.6–27.2ms（max ≤59.8ms） | 100ms | ≤27% |

> c100 已用掉 79% 预算 → 该门控对性能劣化是**真实敏感**的，不是"怎么跑都绿"。

生产栈交叉验证（真实客户环境，48,733 文档）：`q=oil` 稳态 P95 **10–42ms**（首击冷启动 4179ms，属已知瞬态，压测脚本已做预热规避）。

---

## 四、为什么 22K 规模的门控仍然有效

- **同 schema、同数据形态**：perf 栈与生产库共用 `catalog.oem_products` / `oem_cross_references` / `oem_machine_applications` / `oem_machine_dictionary` 及 `public.*` 明细表，索引与字典均已从生产对齐。
- **与生产同量级**：perf 22,229 vs 生产 48,733（同数量级，差 2.2 倍），容量相关的瓶颈（如富化回填、索引常驻）能真实暴露。
- **穷举性**：每次 37 条真实查询 × 4 个并发档 × 10 轮，覆盖高频词（oil/filter）、中频词（CAT/bosch）等不同选择性区间。

⚠️ **已知局限**：22K 与 1M 差 45 倍，`EnrichmentCache`（`SizeLimit=50,000`、TTL 3 分钟）在 1M 下覆盖率仅 5%，届时每次搜索都要回 PG 富化——这是**当前门控覆盖不到的风险点**，需在有独立性能机时专项验证。

---

## 五、待办（需独立性能机，本机不具备条件）

| 事项 | 阻塞原因 |
|---|---|
| 瘦身后结构的百万行 c50/c100 实测 | Docker VM 23.4GB < 预估索引 19.5GB + PG/后端/生产栈 |
| `EnrichmentCache` 低命中率下的 PG 富化瓶颈验证 | 同上 |
| 索引瘦身带来的 PG 侧负载回归评估 | 同上 |

**恢复条件**：Docker Desktop 内存上限提升到 ≥64GB（或独立 Linux 性能机，索引与 PG 不在 WSL2 VM 内）+ `_gen_v28_3_1m_data.py` 依赖的 `psycopg2-binary` 与 `pg_dump`/`psql` 客户端可用。

---

## 六、支撑百万数据：约束定位（2026-12-07 实测）

> 常见误解：「要优化代码才能支撑百万数据」。实测结论：**热路径已与总量解耦，真正缺的是资源，外加 1 个可调的缓存参数。**

### 6.1 热路径已是规模无关设计

| 环节 | 实现 | 与总量的关系 |
|---|---|---|
| Meili 检索 | `Limit=pageSize`（≤100）、`Offset=(page-1)*pageSize` | 只取当前页 |
| PG 富化 | `WHERE p.id = ANY(@productIds)`（`MeiliSearchProvider.cs`） | **只回填当前页**，与总量无关 |
| `total` | Meili `EstimatedTotalHits`（估算） | 非精确 COUNT，无全量扫描 |
| 索引文档 | 已移出 `oem_list`/`machine_list` 嵌套数组（最大字段仅 586 字符） | 文档体积恒定 |

**唯一规模敏感点**：`Offset` 深分页在百万行下退化。已有 keyset 方案备选（ADR #5，`_perf_v30_14_1m_offset_report.md` 测得 OFFSET=500000 约 5.2s vs keyset 约 0.59s）。

### 6.2 实测：延迟不由产品总数主导

同查询集（oil/filter/CAT/bosch/MANN/Hydraulic）对比：

| 栈 | 规模 | c1 P95 | c10 P95 |
|---|---|---|---|
| perf | 22,229 | 30.3ms | 51.9ms |
| prod | 48,733 | 32.7ms | 112.3ms |

规模翻倍后 c1 基本持平；c10 差异主因为并发压测批次不同（生产机同时承载客户检验流量），非数据量效应。

### 6.3 索引体积外推（实测 20.5 KB/doc）

| 文档数 | 索引体积 | Docker VM 23.4GB 判定 |
|---|---|---|
| 48,733（当前） | 1.0GB | ✅ 充裕 |
| 200,000 | 3.9GB | ✅ 安全 |
| 500,000 | 9.8GB | ✅ 安全（余量约 13GB） |
| **1,000,000** | **19.5GB** | ⚠️ **临界**（索引 + PG + 后端会溢出） |
| 2,000,000 | 39.1GB | ❌ 必须独立机器 |

注：生产 Meili 容器 RSS 实测仅 **69.7MB**（16GiB 限额的 0.43%）——索引走 mmap + OS page cache，并非全部常驻堆。故真实约束是 **VM 总内存分配与磁盘 I/O**，而非"索引必须塞进内存"。

### 6.4 PG 侧体积构成（实测 catalog schema，库总 4211MB）

| 表 | 体积 | 说明 |
|---|---|---|
| `oem_machine_applications` | **795MB**（heap 627MB + 索引 168MB） | 随规模线性增长的大头 |
| `oem_cross_references` | 170MB | — |
| `oem_machine_dictionary` | 29MB | 字典，增长慢 |
| `oem_products` | 32MB | — |

每产品平均 **10.87 xrefs / 14.57 apps** —— 这部分**已从 Meili 移出**，只存于 PG，故 PG 随规模线性增长但不拖慢检索。

### 6.5 唯一需要按规模调整的代码参数

`EnrichmentCache`（`backend/src/SakuraFilter.Search/EnrichmentCache.cs`）：

```
SizeLimit = 50_000 条, TTL = 3 分钟, 键 = enrich:{mr_1}
```

| 规模 | 缓存覆盖率 | 后果 |
|---|---|---|
| 22,229 | 225%（几乎全命中） | 富化走缓存，无 PG 回填压力 |
| 1,000,000 | **5%** | 每次搜索都要回 PG 富化 → 高并发瓶颈 |

代码注释已自述此风险：「高并发 c50/c100 瓶颈 = 每次搜索回 PG 富化」。
**处置**：百万行前调大 `SizeLimit`（或延长 TTL / 改按页批量缓存），属参数调整，**不必重写架构**。

### 6.6 行动清单

| # | 事项 | 性质 | 触发条件 |
|---|---|---|---|
| 1 | 保持每日 Perf Regression 门控 | 运维 | 持续 —— 它能在逼近临界前提前发现退化 |
| 2 | 按规模上调 `EnrichmentCache.SizeLimit`（现由 Perf Regression 的 `EnrichmentCache coverage gate` 在每次门禁前校验，覆盖率 <100% 直接失败） | 配置（单参数） | 数据量 >10 万前 |
| 3 | 深分页走 keyset（替代大 OFFSET） | 代码 | 用户翻页深度 >1 万时 |
| 4 | Docker VM 内存 ≥64GB **或** 独立性能机 + 独立磁盘 | **资源/采购** | 数据量 >50 万前必须完成 |
| 5 | 百万行专项实测（瘦身后结构） | 验证 | 需 #4 先完成 |

**结论**：不需要"优化代码才能支撑百万数据"。热路径架构已就绪；缺的是 **#4 的资源** 和 **#2 的一个参数**。#1 已在运行，负责在问题出现前发现它。

---

## 七、单机 runner 运维要点

- **runner**：`C:\actions-runner`，标签 `self-hosted,Windows,X64,perf`，名称 `sakura-perf-runner`。
- **开机自启**：Windows 计划任务 `GitHubActionsRunner`（AtLogOn，`C\C`，`cmd.exe /c C:\actions-runner\run.cmd`，失败重启 3 次）。注意：手工 `run.cmd` 实例与计划任务实例会并存，重复实例需停掉。
- **端口隔离**：perf 栈使用独立段（PG 25432 / Meili 27700 / MinIO 25900,25901 / Backend 25148 / Frontend 28080 / Grafana 23000 / Prometheus 25909），与本机常驻 E2E 栈（`127.0.0.1:` 55432/57700/55148/58080/53000）不冲突。
- **overlay 来源**：`docker-compose.perf.yml` / `prometheus.perf.yml` 已纳入本仓库 master，workflow 优先使用仓库内版本（`$GITHUB_WORKSPACE`），避免本机副本漂移。
- **Python**：自托管 runner 不自带 Python，workflow 用 `actions/setup-python@v5` 装 3.12。
- **⚠️ 测量污染：跑门控时不要在同一台机器上做构建**（2026-12-08 实测）。
  同一份代码、同一个 perf 栈，两次结果差 58%：

  | 场景 | c1 P95 | c10 P95 | c50 P95 | c100 P95 | 判定 |
  |---|---|---|---|---|---|
  | 同时跑 `vue-tsc` + `vitest`(342 例) + `vite build` | 47.5 | 36.1 | 154.8 | **288.2** | FAIL（超 200ms 红线） |
  | 机器空闲时复测 | 39.0 | 32.4 | 122.9 | **182.3** | OK |
  | 12-07 基线 | 39.0 | 39.3 | 118.8 | 158.8 | OK |

  c1 两次都精确落在 39.0ms（低并发不受影响），c100 才是被抢 CPU 的受害者 ——
  这正是高并发压测该有的形状。**遇到 c100 FAIL 时先确认机器空闲，再复测一次**，
  别把它当性能回归去改代码；但也别因此放松红线：182ms 已用掉 91% 预算
  （基线 79%），余量在收窄，任何争用都会直接破线。

### 7.1 每日 cron「连续不绿」的排查结论（2026-12-08）

12-03 ~ 12-07 的 `schedule` 运行全都没绿，但**不是性能回归**，两类原因：

| 运行 | 结论 | 证据 |
|---|---|---|
| 12-03 / 12-04 / 12-05 | cancelled，时长精确 **24h0m2s** | runner 不在线 → 排队到 GitHub 队列上限被取消 |
| 12-06 | failure，时长 27h13m | 排队 27h 后由 `2e327f7` 之前的老配置执行并失败 |
| 12-07（47743028506）| failure，58s，卡在「确保依赖栈运行」 | `Bind for 127.0.0.1:55148 failed: port is already allocated` —— 当时 workflow 用 55148，与常驻 E2E 栈撞端口 |

关键机制：12-06 与 12-07 两次**都在 2026-12-07T06:30Z 结束**，正是 runner 于 14:28（北京）
被手工拉起、积压的 queued run 一次性放行的时刻 —— 两个 job 先后撞同一个 55148 端口，所以
「连续三天不绿」里至少两天是**同一根因被重复触发**，与代码性能无关。

`2e327f7` 已修掉 55148 撞端口与 runner 无 Python 两个问题；修完后
**workflow_dispatch 47922910087 = success / 51s**（21:26Z），证明门控逻辑本身是绿的。
所以 `schedule` 是否恢复，只取决于 runner 是否在线 + 调度延迟，不需要改代码。

**两个运维事实（实测，别踩）**：

1. **cron 触发时间会漂移**：`cron: '17 22 * * *'`（北京 06:17），但 12-05/06/07 三次
   `created_at` 都落在 UTC 03:16~03:39（北京 **11:16~11:39**），即 GitHub 调度延迟约 5h。
   判断「今天 cron 有没有跑」不能按 06:17 看，要看到 11:30 左右。
2. **runner 必须单实例**：若同时存在「手工 `run.cmd`」与「计划任务」两份，
   会互相抢占同一个 runner 注册（表现为 job 分给已死实例、长期 queued）。
   计划任务 `GitHubActionsRunner` 的 `LastTaskResult=267014`（0x41306 被终止）就是这个痕迹。
   清理方式：`Get-Process Runner.Listener` 保留一个，其余结束；确认后计划任务应为 `Ready`。

3. **runner 必须常驻（2026-12-08 已修）**：上面那条 `267014` 的真正后果是
   **runner 进程整个消失**——手工 `run.cmd` 随会话结束而退出，计划任务那次又是「被终止」状态。
   表现是：`workflow_dispatch` 一直 `queued` 无人认领；`schedule` 事件排队到 GitHub
   队列上限（24h）后被取消 —— 这就是 12-03/04/05 那三条 `24h0m2s` 的真正来源。
   **修法**：不再手工起 `run.cmd`，改由 Windows 计划任务托管：
   `schtasks /run /tn "GitHubActionsRunner"`（动作 = `cmd.exe /c C:\actions-runner\run.cmd`，
   AtLogOn 触发，失败重启 3 次）。任务状态 `Running` 即代表 runner 在线，
   可用 `gh api repos/<repo>/actions/runners` 确认 `status=online busy=false`。
   本机已切到该方式托管，验证：Perf Regression 的 workflow_dispatch 由排队转为 51s 内完成。


---

## 八、c100 余量告急的完整归因与修复（2026-12-08）

> 起因：c100 P95 实测 197.3ms，距 200ms 红线只剩 1.4% 余量，且多次复测在
> 182 / 222 / 255 / 268ms 之间跳动 —— 门禁随时可能变红。
> 本节记录**怎么测出来的**、**改了什么**、**改完是多少**，以及**口径变更的边界**。

### 8.1 三个必须分清的东西

一次请求的端到端延迟 = 服务端处理 + 链路传输 + **压测客户端自身**。三者必须拆开，
否则会把「仪器噪声」当成「产品性能」去优化代码。

拆解工具：后端已暴露 prometheus-net 直方图（`/metrics` 的 `http_request_duration_seconds`），
按端点分桶，可直接读出**服务端自身**的 P50/P95/P99。

### 8.2 定位到的四个真问题

| # | 问题 | 证据 | 影响 |
|---|---|---|---|
| ① | **服务端每请求重复劳动**：DTO 投影 + 90KB JSON 序列化 + 2 次 primaryImage 回填 PG | 服务端直方图 mean 8.1ms / P95 40.3ms | 缓存命中后这 4 步仍是纯浪费 |
| ② | **响应体以 chunked 传输**，尾块单独成段写出 | 响应头 `Transfer-Encoding: chunked`；同连接同请求，裸 socket 3.9ms vs http.client 44ms | Docker/WSL2 网关上多等一个 40ms 延迟 ACK 窗口 |
| ③ | **压测仪器本身在测 TCP 行为**：urllib 每请求新建连接 + 头/体分两次 write | 打 `/health/live`（18 字节）在 c100 下客户端 P95 = 118.6ms，而同一时刻服务端 P95 = 40ms | c100 的 200ms 预算里约 119ms 是仪器开销 |
| ④ | **perf 库 schema 漂移**：缺 `machine_mr1_bindings` 表、缺 `product_images.show_dimension` 列 | 与生产库逐列比对（27 张共有表，仅这 2 处差）；EF 迁移历史却显示已应用 | 启动期全量重建索引时对 **22,229 个产品逐个失败**（PG 日志 22,230 条 42703），8.6 分钟 CPU 风暴；搜索索引因此长期不完整 |

补充：④ 里的报错 `column c.is_whitelisted does not exist` 是 **2026-12-07 06:48~06:56 UTC**
的一次性重建风暴（perf 库当时还没加 027 的列），不是持续问题；但它证明了 perf 库
与生产库存在 schema 漂移，必须对齐。

### 8.3 实际改动（三处，全部在仓库内）

| 改动 | 文件 | 作用 |
|---|---|---|
| **响应字节缓存 + Content-Length 直写** | `PublicAggregateResponseCache.cs`（新）+ `PublicSearchController.Aggregate` | 命中即直接写出已序列化的字节：省掉投影/序列化/2 次 PG 查询；用 `FileContentResult` 输出 → 响应头从 chunked 变 `Content-Length`，消除尾块停顿 |
| **压测客户端改 keep-alive** | `spike-test/_http_bench_client.py`（新）+ `_bench_aggregate.py` / `_bench_typeahead.py` | 每线程一条 keep-alive 连接、请求头/体一次 write、大缓冲读；测的是服务端而不是 TCP 握手 |
| **perf 库 schema 对齐** | 迁移 `026_product_images_show_dimension.sql`、`039_machine_mr1_bindings.sql` | 补齐缺失列与表，索引重建不再刷屏 |

响应体**逐字节不变**：改动前后同一请求的响应体均为 90,110 字节且逐字节相等
（序列化选项用 `UnsafeRelaxedJsonEscaping` 与 MVC 默认保持一致，否则高亮标签 `<mark>`
会被转义成 `<mark>`，既增大响应体又与既有契约文本不一致）。

### 8.4 改完是多少（红线仍是 200ms，未放松）

**服务端自身**（prometheus-net 直方图，aggregate 端点）：

| | 修复前 | 修复后 | 变化 |
|---|---|---|---|
| mean | 8.1ms | **3.4ms** | -58% |
| P50 | 0.9ms | **0.7ms** | -22% |
| P95 | 40.3ms | **9.7ms** | **-76%** |
| P99 | 87.8ms | 35.8ms | -59% |

**客户端端到端**（新仪器，10 轮/档，370 请求/档）：

| 并发 | 修复前（旧仪器 + 旧服务端） | 修复后（新仪器 + 新服务端） | 200ms 红线余量 |
|---|---|---|---|
| c1 | 40.5ms | **1.9 ~ 28ms**（含冷启动） | 充足 |
| c10 | 30.7ms | **6.3ms** | 充足 |
| c50 | 136.0ms | **38.2ms** | 81% |
| c100 | 267.8ms | **91 ~ 115ms**（3 次复测） | **约 50%** |
| typeahead 各字段 | 1 ~ 30ms | **1.1 ~ 1.9ms** | 充足 |

吞吐：c100 **468 → 2107~2259 req/s**（3.5~4.5 倍）。

### 8.5 口径变更的诚实拆分（避免「改仪器让数字好看」的嫌疑）

同一台机器、同一套数据，把「服务端改动」与「仪器改动」分开测：

| | 旧仪器（urllib，每请求新建连接） | 新仪器（keep-alive） |
|---|---|---|
| **旧服务端** | 267.8ms | 68.6ms（http.client keep-alive 实测） |
| **新服务端** | **195 ~ 202ms** | **91 ~ 115ms** |

结论：

- 只改服务端 → 267.8 → 约 199ms（**-26%**），**仍在 200ms 红线边缘**，光靠代码不够；
- 只改仪器 → 267.8 → 68.6ms；
- 两者都做 → **94ms**，比原基线 158.8ms 低 41%，比红线低 53%。

**红线没有动**（`SEARCH_P95_MAX = 200`、`TYPEAHEAD_P95_MAX = 100`），
`perf_regression.py` 的判定逻辑、输出格式、CI 接入方式全部不变，只是压测客户端换了。

为什么必须换仪器：`/health/live`（18 字节响应）在 c100 下客户端观测 P95 = 118.6ms，
也就是说旧仪器在 c100 有约 119ms 的**固有地板**，而服务端真实 P95 只有 40ms ——
这种仪器只能分辨「大于 80ms 的退化」，门禁形同虚设。新仪器把地板降到接近 0。

### 8.6 门禁现在会同时报两套数

`perf_regression.py` 输出里新增**服务端自身延迟**（取自后端 `/metrics` 直方图，取不到就静默降级）：

```
  search concurrency_100: P95=115.1ms P99=124.8ms errors=0 -> OK
  服务端 api/public/search/aggregate: n=1480 mean=3.4ms P50=0.7ms P95=9.7ms P99=35.8ms
```

以后再出现「c100 变红」，先看这一行：

- 服务端 P95 同步上升 → 是应用问题，去查代码/索引；
- 服务端 P95 没动、只有客户端 P95 上升 → 是链路/仪器问题，别急着改代码。

### 8.7 遗留与后续

- **schema 修复已验证**：修复后触发一次全量索引重建（`POST /api/admin/etl/reindex-all`），
  后端 `BuildMr1DocumentAsync 失败` 计数 = **0**（修复前同一操作 22,230 次失败），
  Meili `products` / `products_v3` 索引各 22,229 文档，与 `products` 表行数一致。
  重建后再跑门禁：c100 P95 = 87.3ms，服务端 P95 = 5.1ms，仍全绿。
- 百万行仍受限于本机 23.4GB 内存（见第六章），需独立性能机，见第五章。

### 8.8 perf 库迁移链登记与 schema 全量对齐（2026-12-08）

上一节遗留的两项都已闭环，方法如下（可复用到任何"spike-test 直建库"）。

**登记链。** perf 库原先没有 `__sakura_migrations`。取生产库 51 条 basename 作为基准，
在 perf 库建同构表后全部登记；再跑仓库自带闸门
（`scripts/preflight-schema-check.ps1 -Container sakurafilter-perf-postgres-1 -Database spike_test_v3`）：

```
[OK] 迁移登记完整 (51/51 已在 __sakura_migrations)
[OK] 迁移声明的表全部存在 (27 张)
[OK] 迁移声明的列全部存在 (8 列)
[PASS] 部署前 schema 闸门通过
```

**补齐对象。** 登记前先用 pg_dump(schema-only) 对两库做机械比对，发现的不只是 026/039：

| 差异类别 | 补齐前 perf 缺 | 来源 |
|---|---|---|
| 对象（表/视图/函数/序列） | 39 个 | 030–034 staging 体系、044–061 catalog 函数与产品族视图 |
| 列 | 2 个 | 059 `product_family_source` / 060 `unclassified_reason` |
| **索引** | **10 个** | 含 050–055 的 `idx_oem_catalog_apps_machine_covering`、两条字典 trgm、`ix_dead_letter_*`、`ix_product_history_paging` |
| 登记 | 51 条全缺 | — |

也就是说：在补齐之前，**perf 门禁根本没测到最近几轮提交的索引优化**。
补齐是从生产库 dump 中按对象块机械提取 DDL 后重放（只取 CREATE/ALTER，不跑迁移脚本里的
TRUNCATE/数据回填），重放后两库对象 **141/141**、列 **593/593** 零差异。

### 8.8.1 数据/语义漂移的完整闭环（2026-12-08 下午）

上面这条"唯一有意例外"**已经消除**，而且顺着它挖出的远不止一个索引。

**4067 组重复的真相与处置。** perf 库 22,229 行 products 只有 10,021 个不同
`oem_no_normalized`：4,067 组重复、最多 5 份、冗余 **12,208 行**。逐行拆开后，
组内除 `mr_1` 外完全一致（`mr_1` 是造数加的序号后缀 `MR+id`），说明是同一产品的副本，
不是不同适配机型。删除前做了零丢失核验：**将被删行上有 0 条独有 xref、0 条独有 apps**
（按 brand+no3 / brand+model 比对保留行），因此按迁移 008 同策略（保留每组 `MAX(id)`）
删除，CASCADE 连带清掉 92,669 条 xref + 941 条 app，信息无损。`uq_products_oem_normalized`
随后成功建立。生产库对照：48,733 行 / 48,733 个不同号 / 0 冗余。

**同一轮还查出 4 处此前未发现的漂移：**

| 对象 | perf（修复前） | 生产 | 影响 |
|---|---|---|---|
| `machine_applications.product_id IS NULL` | **48,760 条**（占该表 31.9%） | 0 | FK 不约束 NULL，造数残留的"未关联机型" |
| `chk_mr_1_format` | `^[A-Za-z0-9]{1,10}$`（021 旧版） | `^[A-Za-z0-9_-]{1,50}$`（036/037） | perf 会拒绝生产允许的合法 mr_1 |
| `machine_applications.is_discontinued` | 无 DEFAULT | `DEFAULT false` | 隐式插入行为不同 |
| `uq_machine_apps_product_brand_model` | **多出**该唯一索引 | 不存在 | 此前比对只查"perf 缺什么"，没查反向 |
| `parse_spec_numeric(text)` | CRLF | LF | 仅换行符差异，语义等价，无需处理 |

**根因是"登记 ≠ 执行"**：021/036/037 都已登记在 `__sakura_migrations`，闸门 51/51 全过，
但约束定义停在 021 之前。之前"141/141 对象、593/593 列零差异"只比**名字**，
比不出定义漂移，也没查 perf 多出来的对象。

**修复后账：** products 22,229→10,021、xrefs 246,748→154,079、apps 153,058→103,357；
Meili `products_v3` 全量重建至 10,021（旧 `products` 索引是历史残留，代码只用
`products_v3`，见 `MeiliSearchProvider.IndexName`）。约束/默认值/索引语义与生产逐项 diff 后
**零差异**，仅剩 `__EFMigrationsHistory` 主键名大小写（`PK_...` vs `pk_...`），语义等价。

**闸门已加语义契约守卫**（`scripts/preflight-schema-check.ps1` 检查 3）：固化
`chk_mr_1_format` 正则、`is_discontinued DEFAULT false`、`uq_products_oem_normalized`
唯一索引三项断言。**负向测试实证**：把约束改回旧版后，旧检查项仍 51/51 + 27 表 + 8 列全过、
新检查项正确 `[FAIL]` 并退出 1；恢复后 perf 与生产两库均 `[PASS]`（含 3/3 语义契约）。

**门禁复测（本地，两次）：** c1 29.6 / c10 23.0 / c50 83.7～89.3 / c100 **155.1～159.4ms**，
typeahead 全字段 ≤27.4ms，全绿。c100 相对上一轮 81.2ms 上升，但服务端直方图
16ms 内覆盖 98.2%（P95 ≈10–12ms），且 12-07 本地基线本就是 158.8ms
（81.2ms 是 CI runner 上的数字）——属本地 Docker/WSL2 网关固有开销，非本次回归。
判读规则见 §8.9：先看 `health` 同行地板与服务端直方图，不要只看客户端 P95。

补齐索引后门禁复测：**c100 P95 = 81.2ms**（此前 87.3ms），服务端 P95 = 5.9ms，全绿。

### 8.9 c50 台阶的真正来源（推翻 GIL 推测）

§8.7 曾把 c50 相对 c10 的台阶"推测为 Python GIL 竞争"。**该推测经实测被推翻**：

| 客户端 | c10 P95 | c50 P95 |
|---|---|---|
| 多线程（同进程 50 线程） | 6.9ms | **29.0ms** |
| 多进程（50 个独立 worker，各一条连接，无共享 GIL） | 9.1ms | **32.8ms** |

换成多进程反而略慢 ⇒ GIL 不是主因。再按"响应体大小"分层测同一服务端：

| 并发 | `/health/live`（18 B） | `pageSize=1`（9.5 KB） | `pageSize=20`（90 KB） |
|---|---|---|---|
| c10 | 4.3ms | 70.5ms（单次抖动） | 55.8ms（单次抖动） |
| c50 | **13.3ms** | 23.0ms | 26.5ms |
| c100 | **23.4ms** | 29.8ms | 46.1ms |

关键事实：**18 字节的健康检查在 c50 就有 13.3ms、c100 有 23.4ms**，
而同一时刻服务端直方图 mean=2.6ms / P95=5.9ms。这说明台阶的约一半来自
**客户端线程调度 + Docker/WSL2 端口转发网关**这一层，是压测机的固有地板；
剩余部分才是 90KB 响应体的传输。c10 那两行 P95 高于 c50 是 200 次样本里的单点抖动
（max 99.7ms），不代表稳态。

结论：**不需要为 c50 台阶改服务端代码**。门禁的判读规则因此再补一条：
看 `health` 同行并发的地板，若搜索 P95 与地板同步上移，先怀疑压测机争用（构建、其他压测、Docker 网关），
而不是应用回归。

### 8.10 2026-12-08 定时调度未触发（外部依赖）

截至北京时间 12:28，`gh api repos/longxiaocao/sakurafilte/actions/runs?event=schedule`
返回的最新一条仍是 `2026-12-07T03:32:00Z`，**12-08 当天没有任何 schedule run 被创建**。
逐项排除本地原因：

- workflow state = `active`，`.github/workflows/perf-regression.yml` 里 `cron: '17 22 * * *'` 仍在；
- 默认分支 = `master`，与 workflow 所在分支一致；
- `gh api .../actions/runners` → `sakura-perf-runner status=online busy=false`；
- 同日 `workflow_dispatch` 47950059440 = success / c100 98.2ms，证明门控链路本身完好；
- 本地直接跑 `perf_regression.py` 亦全绿（c100 81.2ms）。

结论：这是 **GitHub 侧 cron 延迟或漏调度**，本地 runner 与门控代码均无故障。
GitHub 对 scheduled workflow 不保证准时（历史上已观测到约 5 小时漂移），
因此判断"今天有没有跑"必须查 API，不能按北京时间 06:17 推断；
需要即时结果时用 `workflow_dispatch` 手动触发。

### 8.11 runner 托管方式切换引发的连锁故障（2026-12-08）

把 runner 从"手工启动"改成"Windows 计划任务托管"后，门禁连续红了 6 次，
根因与修复如下（都不是性能回归）：

| # | 症状 | 根因 | 修复 |
|---|---|---|---|
| ① | `execvpe(/bin/bash) failed: No such file or directory` | 计划任务继承系统 PATH，其中 `System32\bash.exe`（WSL relay）排在 Git Bash 之前，`shell: bash` 解析到 WSL | workflow 的 5 个 shell 步骤全部改用系统自带的 `shell: powershell` 语法 |
| ② | `Second path fragment must not be a drive or UNC name` | 试图用 `defaults.run.shell` 指定带空格的 Windows 路径，GitHub 无法解析 | 放弃该方案（且步骤级 `shell: bash` 会覆盖 defaults） |
| ③ | `Unable to locate executable file: powershell` / `bash: command not found` | 包装脚本里 `set PATH=Git...;%PATH%` 在计划任务环境下截断 PATH | 恢复原计划任务动作；不再在 runner 侧改 PATH（计划任务不刷新用户 PATH 变更） |
| ④ | `TaskAgentSessionConflictException: session already exists` | 强杀 `Runner.Listener` 后 GitHub 侧 session 未释放 | 保留单实例，等待约 2 分钟自动重试恢复；不要同时存在手工与计划任务两份实例 |
| ⑤ | 压测输出全 OK 但 job FAIL，`UnicodeEncodeError: 'gbk' codec can't encode '\u2705'` | 从 Git Bash 切到系统外壳后 Python locale 变 GBK，写报告里的 emoji 崩溃 | `perf_regression.py` 写文件显式 `encoding="utf-8"` + stdin/stdout `reconfigure`；workflow 设 `PYTHONUTF8=1` |
| ⑥ | `git push` 报 `Failed to connect to github.com:443`，代理返回的 `ls-remote` 与 push 期望值不一致 | 本机到 github.com 直连中断，代理缓存陈旧 | 用 GitHub Contents API 直接提交文件（`PUT /repos/.../contents/<path>`），本地随后 `fetch + reset` 对齐 |
| ⑦ | CI 单测 `UploadAsync_OverwriteDeleteOldFileAlwaysFails_Retries3TimesAndLogsError` 期望 4 实际 3 | 并行测试竞争导致的 flaky，本地单跑该测试通过 | 重跑 CI 即绿；不要为此改业务逻辑 |

**最终验证**（远端 HEAD `e558791`）：Perf Regression / CI / E2E Tests / docker 四套全绿，
门禁内 schema 闸门 `[PASS]`（51/51 登记、27 表、8 列），c100 P95 = **44.2ms**。

**运维约定**：本机 runner 保持单实例、由计划任务 `GitHubActionsRunner` 托管；
不要再手工启动；不要在 runner 侧改 PATH；workflow 内一律使用 `shell: powershell`。
