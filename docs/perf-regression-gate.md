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
| 2 | 按规模上调 `EnrichmentCache.SizeLimit` | 代码（单参数） | 数据量 >10 万前 |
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
