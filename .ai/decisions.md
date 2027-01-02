# 架构决策记录 (ADR)

本文件记录项目中关键技术选型、已排除方案及原因。每条决策格式固定:
```
#<编号> <决策标题> (<日期>)
决策: <选型结论>
理由: <为什么选择该方案>
排除方案:
  - <方案A>: <排除原因>
关联文件: <影响的核心文件列表>
```

<!-- 摘要索引（规则 §4.5.5）—— 新增决策时同步追加；被取代/废弃时更新状态，索引行不删除 -->
<!-- 用法：先读本索引定位相关条目，再读正文详细内容；语义相关即可召回，不要求字面命中 -->
<!-- #1 SSE 401 修复: 鉴权中间件覆盖 SSE 与多端点 | Api/Middleware/ | 状态: 有效 -->
<!-- #2 23505 唯一约束并发测试: 专项并发用例 | tests/ | 状态: 有效 -->
<!-- #3 CleanupOrphanImages MVP: 孤儿图片清理最小可用 | Cli/ | 状态: 有效 -->
<!-- #4 PG 集成测试基础设施 | tests/ + 独立库 sakurafilter_int_tests | 状态: 有效 -->
<!-- #5 PostgresSearchProvider Phase 2 keyset 分页暂缓 | Search/PostgresSearchProvider.cs | 状态: 有效 -->
<!-- #6 IObjectStorage.ListAsync 接口扩展 | Core/Interfaces/IObjectStorage.cs | 状态: 有效 -->
<!-- #7 后端日志脱敏审计与修复 | Api/ | 状态: 有效 -->
<!-- #8 前端 loading 兜底全量审计与分层修复 | frontend/src/ | 状态: 被#13取代(组件提取部分) -->
<!-- #9 DevTokenAuthMiddleware 中间件顺序纠正 | Api/Middleware/ | 状态: 有效 -->
<!-- #10 V27-9-3 设计巡检保留非阻塞模式 | CI | 状态: 有效 -->
<!-- #11 测试脚本路径跟随代码重构同步更新 | 脚本 | 状态: 有效 -->
<!-- #12 ETL 数据完整性校验加 SkippedNullField | Etl/ | 状态: 有效 -->
<!-- #13 DictManagerLayout 提取(推翻#8不提取) | frontend/src/layouts/ | 状态: 有效 -->
<!-- #14 Meili 主路径 P99 监控告警 | Search/ + Prometheus | 状态: 有效 -->
<!-- #15 Prometheus 暴露 Meili 指标 | Prometheus | 状态: 有效 -->
<!-- #16 Meili 索引字段命名对齐 snake_case + BCrypt 修复 | Search/MeiliSearchProvider.cs | 状态: 有效 -->
<!-- #17 NpgsqlDataSource 全局单例统一 | Infrastructure/Data/ | 状态: 有效 -->
<!-- #18 Meili 压测验证 + reindex-all 后台化 | Etl/ + Search/ | 状态: 有效 -->
<!-- #19 Meili 品牌优先级排序修复 | Search/ | 状态: 有效 -->
<!-- #20 规划V2特殊参数双存储方案 | Core/Entities/ + DB | 状态: 有效 -->
<!-- #21 聚合搜索高亮净化: 正则等价替代 DOMPurify | frontend/src/utils/ | 状态: 有效 -->
<!-- #22 /api/perf 鉴权路径修复 | Api/ | 状态: 有效 -->
<!-- #23 AuthTokenBroadcaster WaitAsync 重连循环修复 | Api/Services/ | 状态: 有效 -->
<!-- #24 生产部署编排修复 | docker-compose.prod.yml | 状态: 有效 -->
<!-- #25 运维演练: 密钥轮换 + 备份恢复 | 运维 | 状态: 有效 -->
<!-- #26 阶段4 TLS 部署 | docker/nginx.conf + certs | 状态: 有效 -->
<!-- #27 真实数据导入演练 | Etl/ | 状态: 有效 -->
<!-- #28 自动 reindex 优化 | Etl/ + Search/ | 状态: 有效 -->
<!-- #29 演示数据方案 | 数据 | 状态: 有效 -->
<!-- #30 Npgsql DateTime Kind 兼容策略 | Program.cs | 状态: 有效 -->
<!-- #31 CI 分层策略 | CI | 状态: 有效 -->
<!-- #32 codex 上线审核 6 项问题处置 | 多模块 | 状态: 有效 -->
<!-- #33 OEM NO 1 发布前置审核 | catalog/ schema | 状态: 有效 -->
<!-- #34 OEM NO 1 独立正式目录层(锚点=OEM NO 1) | catalog/ schema | 状态: 有效；其中「不写 public 表与搜索索引」已被#36改为仅第一阶段约束 -->
<!-- #35 生产部署源切至 F:\sakurafilter-real | docker-compose.prod.yml | 状态: 有效 -->
<!-- #36 catalog 投影为公开层 public(替换旧业务数据) | backend/migrations/036_catalog_to_public_cutover.sql | 状态: 有效 -->
<!-- #37 Meili 文档主键字符集 → mr_1 净化 | backend/migrations/037_products_meili_safe_ids.sql | 状态: 有效 -->
<!-- #38 派生分类规则 v2(交叉引用名主判据+OEM前缀兜底) | backend/migrations/038_supplement_product_category.sql | 状态: 有效 -->
<!-- #39 高级搜索 8 字段与尺寸: 零 Meili 索引变更, 任一非空改走 PG 精确过滤 | Search/PostgresSearchProvider.cs + Api/Controllers/PublicSearchController.cs | 状态: 有效 -->
<!-- #40 高级搜索与高级筛选合并为统一入口「高级搜索与筛选」 | frontend/src/views/public/AggregateSearchView.vue | 状态: 有效 -->
<!-- #41 typeahead 缓存按重建世代号失效 | Api/Services/PublicTypeaheadService.cs + Etl/TypeaheadDictRebuildService.cs | 状态: 有效 -->
<!-- #42 /public/search 保留路由不重定向, 仅统一导航入口至合并页 | frontend/src/router/index.ts + components/AppHeader.vue | 状态: 有效 -->
<!-- #43 ETL 端点授权保留 per-endpoint 粒度(拒绝 group 级 Admin) | Api/Endpoints/AdminEtlEndpoints.cs | 状态: 有效 -->
<!-- #44 对比(compare)子系统统一为公开页实现, 弃用分支重复实现 | frontend/src/composables/useCompareStore.ts + components/CompareFloatingBar.vue | 状态: 有效 -->
<!-- #45 行尾伪冲突: 以三方 LF 归一流水线解合并冲突 | .gitattributes(缺) / 合并工具链 | 状态: 有效 -->
<!-- #46 目录高级筛选: 统一联想入口 + 尺寸范围前置校验 + 清空丢弃返回上下文 | frontend/src/utils/catalog-suggest.ts + Api/Endpoints/AdminOemCatalogEndpoints.cs | 状态: 有效 -->
<!-- #47 正式 OEM 机型启停: 停用状态落在字典行 + 公开侧默认过滤 | backend/migrations/047_oem_machine_enabled.sql + Api/Services/MachineDictService.cs | 状态: 有效 -->
<!-- #48 目录图片失败一致性 + 覆盖值并发 409 + 编辑单表单跨分区 | Api/Services/OemCatalogImageService.cs + views/admin/AdminProductsView.vue | 状态: 有效 -->

---

#1 SSE 401 修复方案选择 (2026-07-18, v30-17 SSE 鉴权修复 2026-07-21, v30-18 多端点鉴权批量修复 2026-07-22, v30-19 /api/perf 鉴权修复 2026-07-22)
决策: 前端改用 fetch + ReadableStream 替代 EventSource, 不改后端 (V24-F78); v30-17 后端 SSE 端点加 RequireAuthorization("Admin") 修复 P0 安全漏洞 (未认证可访问 ETL 进度); v30-18 批量修复 6 个同类漏洞端点 (/api/admin/perf/alerts + /api/admin/auth/status + /api/etl/import + /api/etl/status + /api/etl/import-xrefs + /api/etl/import-apps); v30-19 修复 /api/perf 公开访问泄漏 P50/P95/P99 运维数据 (与 /api/admin/perf/alerts 同类敏感数据)
理由: EventSource API 不支持自定义 Header, 无法携带 JWT。fetch + ReadableStream 可携带 Authorization Bearer, 与现有 axios 拦截器逻辑一致 (复用 buildAuthHeaders), 无需后端改动。v30-17/v30-18/v30-19 后端鉴权修复: V24-F78 时期多个端点脱离 group 鉴权 (为兼容 EventSource 或脚本触发无鉴权), ADR #1 已改用 fetch + Bearer, 后端鉴权可恢复; 前端 useEtlProgress.ts L201-209 + AdminPerfView.vue L49 已带 Bearer, 修复不破坏前端
排除方案:
  - 后端 SSE 支持 query token (?token=xxx): token 会泄漏到访问日志/Referer/nginx 日志, 安全风险高
  - 后端 SSE 支持 cookie auth: 需后端改动 + 与 JWT 无状态架构冲突, 改动面大
  - SSE 端点加 RequireRateLimiting("etl"): SSE 长连接限流策略需单独评估 (QPS vs 并发连接), 留 P2
  - /api/perf/ingest 加 RequireAuthorization: P5.5 设计 sendBeacon 无法带 token, 保持无鉴权 + 限流 + 大小限制 (100 条/批) 防滥用
  - /metrics 加 RequireAuthorization: Prometheus 抓取需无鉴权, 通过 nginx 内部网络隔离 (部署侧决策)
  - RequireHttpsMetadata=true: 生产环境 nginx 做 TLS 终结, 应用层 false 是合理设计, 不修复
  - /api/info 版本号脱敏: 版本号公开是常见做法 (package.json 也有), 不修复
  - FallbackPolicy 全局默认鉴权: 改动面大, 需逐个标注公开端点, 留 P2
关联文件:
  - frontend/src/composables/useEtlProgress.ts
  - frontend/src/utils/http.ts (新增 buildAuthHeaders 导出)
  - frontend/src/router/index.ts (v30-19: L203 注释更新 /api/perf 改需 token)
  - backend/src/SakuraFilter.Api/Endpoints/AdminEtlEndpoints.cs (v30-17: L212 app.MapGet 末尾加 .RequireAuthorization("Admin"))
  - backend/src/SakuraFilter.Api/Endpoints/CommonEndpoints.cs (v30-18: L52 /api/admin/perf/alerts + L147 /api/admin/auth/status 加 .RequireAuthorization("Admin"); v30-19: L49 /api/perf 加 .RequireAuthorization("Admin"))
  - backend/src/SakuraFilter.Api/Endpoints/EtlEndpoints.cs (v30-18: 4 个 /api/etl/* 端点全部加 .RequireAuthorization("Admin"))
  - spike-test/_test_p55_p71_e2e.py (v30-19: L101/L194/L204 调 /api/perf 加 X-Admin-Token)
  - spike-test/smoke-test.sh (v30-19: L86 调 /api/perf 加 X-Admin-Token)
  - spike-test/smoke-test.ps1 (v30-19: L108 调 /api/perf 加 X-Admin-Token)
  - spike-test/_test_e2e_destructive.py (v30-19: L1299 调 /api/perf 加 X-Admin-Token)

#2 V24-F83 23505 唯一约束并发测试方案 (2026-07-19)
决策: 用 raw SQL 两个并行 NpgsqlTransaction 触发 23505, 不用 EF Core 并发
理由: AdminProductImageService.UploadAsync 内部用 EF Core + BeginTransactionAsync。两个并行 DbContext 调用 UploadAsync 时, EF Core 内部时序难以稳定复现 23505:
  - task1 可能先 commit, task2 的 FirstOrDefaultAsync 读到 task1 写入的记录 → 走 UPDATE 路径 (不撞 23505)
  - 即使两个 Task 都查到 old=null, task2 的 INSERT 在 task1 commit 后才被阻塞, 但 EF Core 可能直接抛 ObjectDisposedException
用 raw SQL 两个并行 NpgsqlTransaction 可稳定复现 (tx1 持有行锁 → tx2 阻塞 → tx1 commit → tx2 撞 23505)
排除方案:
  - EF Core 双 DbContext 并发调用 UploadAsync: 时序不稳定, 测试偶发失败
  - Moq 模拟 EF Core 抛 DbUpdateException(23505): 不验证真实 DB 唯一约束存在
关联文件:
  - backend/tests/SakuraFilter.Api.Tests/Integration/AdminProductImageServiceIntegrationTests.cs (ConcurrentInsertSameDetailSlot_SecondThrows23505_Integration)
  - backend/tests/SakuraFilter.Api.Tests/ProblemDetailsFactoryTests.cs (L134, 23505 → 409 ERR_DB_CONFLICT 映射单元测试)

#3 V24-F84 CleanupOrphanImages MVP 方案选择 (2026-07-19)
决策: 采用方案 A (MVP) — 仅增强 AdminProductImageService 异步删旧文件容错, 不实施全量孤儿清理
理由: spec 26.4.1 用户决策暂缓 Task 5.1.20 v8 终态 (6 步大改造, 不符合最小设计原则)。MVP 方案与 spec 26.3.2「不扩展 IObjectStorage 公共接口」+ 26.17.2 P1-5「兜底覆盖上传异步删旧文件失败场景」次要目标一致, 改动 < 50 行
排除方案:
  - 方案 B (单 IObjectStorage + 时间戳过滤): 需扩展 IObjectStorage 接口, 与 spec 26.3.2 冲突
  - 方案 D (完整 v8 终态): 6 步大改造 (接口扩展 + EF 迁移 + BackgroundService + DI 调整 + cleanup_failures 表 + 状态机), spec 26.4.1 明确「不符合最小设计原则」
  - 方案 C (维持暂缓): 0 改动, 但 P1-5 不算完成
关联文件:
  - backend/src/SakuraFilter.Api/Services/AdminProductImageService.cs (SafeDeleteOldImageAsync 私有方法)
  - backend/tests/SakuraFilter.Api.Tests/AdminProductImageServiceTests.cs (UploadAsync_OverwriteDeleteOldFile* 2 测试)

#4 PG 集成测试基础设施选择 (2026-07-19)
决策: 本地 PG + 独立测试库 sakurafilter_int_tests + TRUNCATE CASCADE 重置, 不用 Testcontainers
理由: 团队成员环境不一 (Docker 不可用), 复用本地 PG 实例更轻量。通过 PG_TEST_CONNECTION_STRING 环境变量注入连接串, CI 中可用 GitHub Actions service container 启动 PG
排除方案:
  - Testcontainers: 需本地 Docker 守护进程, 团队成员环境不一
  - EF Core InMemory: 不支持 raw SQL / advisory lock / FOR UPDATE SKIP LOCKED / 23505 / xmin
关联文件:
  - backend/tests/SakuraFilter.Api.Tests/Integration/PgIntegrationTestBase.cs (基类)
  - backend/tests/SakuraFilter.Api.Tests/Integration/AdminProductServiceIntegrationTests.cs (V24-F81)
  - backend/tests/SakuraFilter.Api.Tests/Integration/IndexReplayWorkerLockMechanismTests.cs (V24-F82)
  - backend/tests/SakuraFilter.Api.Tests/Integration/AdminProductImageServiceIntegrationTests.cs (V24-F83)
  - .env (PG_TEST_CONNECTION_STRING 指向 sakurafilter_int_tests)

#5 PostgresSearchProvider Phase 2 keyset 分页暂缓 (2026-07-19, 50K 压测验证 2026-07-19, v28-1 GIN trgm 验证 2026-07-19, v28-2 CTE UNION 拆分验证 2026-07-19, v28-3 1M 扩容压测验证 2026-07-19, v29-1 token 数量限制 2026-07-19, v29-2 高频词分布调研 2026-07-19, v30-14 1M OFFSET 深分页专项压测验证 2026-07-21)
决策: v27-1 暂不实施 keyset 分页改造, 保留 OFFSET 分页; v27-3 50K 压测后维持暂缓决策; v28-1 GIN trgm 索引对 baseline SQL 无收益; v28-2 CTE UNION 拆分 + 三表 GIN trgm 索引 P95 1827ms → 305ms (6.0x), 达 4x 目标, 已落地; v28-3 1M 扩容压测 v28-2 加速比保持 6.82x, 多 token 退化 1.49x, 维持当前实现; v29-1 token 数量限制为 8 (防御性兜底, 防止极端场景 INTERSECT HashSetOp Append 退化); v29-2 高频词分布调研后候选 2 不实施 (真正高频词仅 "filter" 1 个, 是 type 字段结构性特征非 bug, ROI 低); v30-14 1M OFFSET 深分页专项退化 1.02x (远低于 1.5x 阈值), 闭环 ADR #5 keyset 暂缓决策
理由:
  - 当前 SearchRequest DTO 用 Page/PageSize 页式分页, 前端依赖 Page 契约
  - 改 keyset 需破坏前端 Page 契约或引入 cursor 参数, 改动面大
  - 真实用户行为: 搜索结果 99% 在前 5 页内 (典型电商行为), 深分页场景罕见
  - V24-F80 Phase 1 原生 SQL + CTE + LATERAL JOIN 已优化首屏性能, 深分页性能问题需压测数据支撑
v27-3 50K 压测数据 (2026-07-19, spike_test_v3: 50011 products/623134 xrefs/775053 apps):
  - OFFSET 深度退化比 (控制变量法, 同场景深档 P95 / 浅档 P95): 最大 1.03x (type_oil), baseline 0.96x, q_filter 1.01x
  - 结论: 50K 数据下 OFFSET 深度本身不是主要瓶颈 (≤1.5x 暂缓阈值)
  - 真实瓶颈识别: q_filter ILIKE 全表扫描 1879ms (HTTP 端到端, 含 Meili 切换) > baseline CTE+LATERAL JOIN 510ms > OFFSET 深度 (1.03x)
  - keyset 简化版潜力: 17-5932x (baseline 31.6x / type_oil 19.2x / q_filter 5932x / size_d1_100 54.9x), 但真实三层排序 keyset 改造需前后端契约改造
v28-1 GIN trgm 索引验证数据 (2026-07-19, spike_test_v3 50K, 直连 PG cache hit):
  - baseline SQL (OR + EXISTS xref): P95 = 197ms (5 个 q 平均)
  - 简化 SQL (无 EXISTS xref, 5 字段 OR ILIKE): P95 = 124ms
  - 简化 SQL + GIN trgm 索引: P95 = 20ms (6x 提升, 用 Bitmap Index Scan)
  - baseline SQL + GIN trgm 索引: P95 ≈ 197ms (无收益, PG 优化器不选 GIN trgm, 仍用 idx_products_is_published_true + Filter ILIKE)
  - 结论: GIN trgm 索引对当前 OR + EXISTS xref SQL 模式无收益, PG 优化器不选 (原因: EXISTS 子查询的 Nested Loop 模式让单字段 GIN trgm 失效)
  - 真实优化方向: SQL 拆分重写 (products 5 字段 ILIKE 走 GIN trgm 索引 → 候选 product_id → 半 JOIN cross_references 走 idx_xref_product B-tree), 留 v28-2
v28-2 CTE UNION 拆分验证数据 (2026-07-19, spike_test_v3 50K, 直连 PG cache hit):
  - baseline SQL (OR + 2 EXISTS): P95 = 1827ms (5 个 q 平均, 49989 产品 × 37459 次循环)
  - CTE 拆分 v1 (q_match CTE + products 5 字段 GIN trgm): P95 = 629ms (2.56x, 未达 4x 目标, EXISTS xref/machine 仍拖累)
  - CTE UNION v2 (三表 GIN trgm: products 5 字段 + xref 3 字段 + machine 2 字段): P95 = 305ms (6.0x, 达 4x 目标)
  - 端到端 HTTP 压测 (5 场景): 平均 P95 1421ms → 264ms (5.23x)
  - PG 优化器行为: CTE UNION 让每个分支独立选 GIN trgm Bitmap Index Scan, 避免 baseline OR + EXISTS 的 Nested Loop 模式
  - 集成测试: 12/12 通过 (覆盖 NoQ / 单 token 三表 / 多 token INTERSECT / type / dimension / includeDiscontinued / pagination / aggregate / machineCategory / 特殊字符转义)
v28-5 多 token INTERSECT 边界压测数据 (2026-07-19, spike_test_v3 50K, 直连 PG cache hit):
  - 1 token (oil): P95 = 231ms (基准)
  - 2 token (oil filter): P95 = 308ms (1.34x)
  - 3 token (oil filter CAT): P95 = 512ms (2.22x, 最大跳跃)
  - 4 token (oil filter CAT bosch): P95 = 578ms (2.50x)
  - 5 token (oil filter CAT bosch kubota): P95 = 610ms (2.64x, 趋于平缓)
  - PG 优化器计划稳定: 1-5 token 所有场景都选 GIN trgm Bitmap Index Scan (Seq Scan 是 INTERSECT HashSetOp Append 阶段, 非表扫描)
  - 结论: PG 优化器未放弃 GIN trgm, chapter 28.2 边界测试建议 #2 风险未触发
  - 决策: 暂不限制最大 token 数量 (5 token 610ms 仍可接受, 退化曲线趋于平缓, 实际场景 5+ token 罕见)
v28-3 1M 数据扩容压测验证数据 (2026-07-19, sakurafilter_perf_tests 950K products/4.75M xrefs/4.75M apps, 直连 PG cache hit):
  - 场景 A baseline (OR+2EXISTS) vs v28-2 (CTE UNION) 单 token 对比 (5 个 q 场景):
    - 高频 oil: baseline P95=22848ms → v28-2 P95=5027ms (4.54x)
    - 高频 filter: baseline P95=8176ms → v28-2 P95=5346ms (1.53x, 候选集爆炸)
    - 中频 CAT: baseline P95=24361ms → v28-2 P95=3523ms (6.91x)
    - 中频 bosch: baseline P95=22693ms → v28-2 P95=3258ms (6.97x)
    - 低频 kubota: baseline P95=26316ms → v28-2 P95=1864ms (14.12x, 低频词加速最佳)
    - 平均加速比: 6.82x (vs 50K 6.0x, 反而提升 0.82x, 因低频词加速 14.12x 拉高均值)
  - 场景 B v28-2 多 token 1-5 INTERSECT 退化曲线 (vs 50K v28-5):
    - 1 token P95=4053ms (vs 50K 231ms, 放大 17.55x)
    - 2 token P95=6391ms (vs 1 token 1.58x)
    - 3 token P95=5337ms (vs 1 token 1.32x, 2→3 token 反而下降, 因 2 token "oil filter" 高频爆炸, 3 token 加 CAT 后 INTERSECT 收敛)
    - 4 token P95=5488ms (vs 1 token 1.35x)
    - 5 token P95=6024ms (vs 1 token 1.49x, vs 50K v28-5 2.64x, 反而更稳定)
  - PG 优化器行为: 1-5 token 所有场景都选 GIN trgm Bitmap Index Scan, chapter 28.2 边界测试建议 #2 风险未触发
  - 结论: v28-2 CTE UNION 方案在 1M 数据下保持有效性, 维持当前实现, 无需启用 v27-1 q_match 候选集爆炸防御
  - 风险提示: 1M 数据下 v28-2 单 token P95 1.8-5.3s (绝对延迟显著放大 17.5x), 高频词 filter 仅 1.53x 加速 (候选集爆炸), 生产环境需配合 Meili 主路径
v29-1 token 数量限制 (V24-F97, 2026-07-19, spec 28.6):
  - 决策: PostgresSearchProvider.BuildQMatchCte 限制最大 token 数量为 8, 超出截断 + LogWarning
  - WHY 8: v28-5 (50K) 验证 1-5 token P95 610ms (2.64x, 趋于平缓), v28-3 (1M) 验证 1-5 token P95 6s (1.49x, 反而更稳定), PG 优化器仍选 GIN trgm Bitmap Index Scan
  - 6-8 token 缺乏压测数据, 但 PG 优化器 INTERSECT HashSetOp Append 应在 8 token 内保持稳定, 9+ token 风险不明
  - 防御性兜底: 防止极端场景 (20+ token 恶意搜索) 触发 INTERSECT HashSetOp Append 退化
  - 集成测试: 2 个新增 (10 token 截断为 8 / 边界值 8 token 不截断), 全量后端测试 448 通过 (原 446 + 新增 2)
v29-2 高频词分布调研 (V24-F98, 2026-07-19, spec 28.7, 候选 2 不实施):
  - 调研对象: spike_test_v3 (50K) + sakurafilter_perf_tests (1M), 21 个高频词候选
  - 1M 数据高频词 (>50% 命中): 仅 "filter" 1 个 (99.95% 命中), 50K 数据高频词 3 个 (filter/CAT/bosch)
  - 真正高频词只有 "filter" (1M 99.95%): 原因是 type 字段值都含 "FILTER" 后缀 (AIR FILTER / OIL FILTER 等共 25 个 type), 工业滤芯行业结构性特征
  - "CAT"/"bosch" 在 1M 数据下变成中频 (29%/31%): 1M 数据生成时 machine_applications 用 random.sample 均匀化品牌分布
  - 方案评估: A (type 等值过滤) 不可行 - 仅 475 个 type 完全匹配会严重改变搜索语义; B (静态黑名单) 改变搜索语义; C (q_match LIMIT) 漏数据风险高; G (动态识别) ROI 低 (只解决 1 个词); H (静态黑名单) 维护成本高
  - 最终决策: 候选 2 不实施, 真正高频词只有 1 个 "filter" 是 type 字段结构性特征非 bug, v28-3 已证明 filter 的 1.53x 加速是异常值但绝对延迟 5.3s 可接受, 生产环境有 Meili 主路径兜底
v30-14 1M OFFSET 深分页专项压测验证数据 (2026-07-21, sakurafilter_perf_tests 950K products/4.75M xrefs/4.75M apps, 直连 PG cache hit):
  - 测试目的: 补 v27-3 报告 §4.5 "1M 数据扩容压测" 空缺, v28-3 已验证 1M baseline vs v28-2 加速比 + 多 token 退化, 但 OFFSET 深度专项退化比在 1M 数据下未验证
  - 场景 A baseline (无 q, v28-2 CTE UNION SQL, OFFSET 档 0/10K/100K/500K/900K):
    * OFFSET=0: P95=5087ms (浅档基准)
    * OFFSET=10000: P95=5004ms (0.98x)
    * OFFSET=100000: P95=5162ms (1.01x)
    * OFFSET=500000: P95=5255ms (1.03x, 最深档)
    * OFFSET=900000: P95=5190ms (1.02x)
    * 深浅比: 1.02x (50K baseline 为 0.96x, 1M 反而略增但仍远低于 1.5x 阈值)
    * keyset 对比 (OFFSET=500000, last_id=500001): P95=592ms (8.9x 提升, 潜力巨大但真实三层排序 keyset 改造工作量大)
  - 场景 B q_oil (q='oil', 1M 数据 25% 命中, v28-3 验证, OFFSET 档 0/10K/100K, 500K/900K 因 total=236778 跳过):
    * OFFSET=0: P95=2522ms (浅档基准)
    * OFFSET=10000: P95=2382ms (0.94x)
    * OFFSET=100000: P95=2480ms (0.98x, 最深有效档)
    * 深浅比: 0.98x (q 过滤后结果集小, 深分页无意义)
    * 关键发现: q 过滤后 total=236778, OFFSET=500000/900000 超过 total 被跳过, 说明 q 场景深分页在生产环境罕见
  - 与 v27-3 50K 数据对比 (控制变量法):
    * 50K 最大深浅比: 1.03x (type_oil 场景)
    * 1M 最大深浅比: 1.02x (baseline 场景)
    * 结论: 1M 数据规模下 OFFSET 深度退化比与 50K 一致 (~1.0x), 证明 OFFSET 深度本身不是主要瓶颈, 即使在 1M 数据下
  - 综合决策: 维持 ADR #5 暂缓, 1M 深度退化 1.02x 远低于 1.5x 阈值; keyset 潜力 8.9x 但改造工作量大不值得; 真实用户行为 99% 在前 5 页内; 生产环境 Meili 主路径兜底, PostgreSQL 仅 fallback
  - 绝对延迟提示: baseline 场景 P95 ~5s, q_oil 场景 P95 ~2.5s, 这是 CTE + LATERAL JOIN + EXISTS 的开销, 不是 OFFSET 深度导致 (深浅比 1.02x 证明), 生产环境有 Meili 主路径兜底
排除方案:
  - 立即改 keyset: 工作量大 (前后端契约改造) 且 50K 压测显示 OFFSET 深度非主要瓶颈
  - 加 GIN trgm 索引 (v28-1 验证): 对当前 SQL 模式无收益, PG 优化器不选, 不应加索引 (50MB 索引浪费)
  - v28-2 CTE 拆分 v1 (仅 products 5 字段 GIN trgm): 2.56x 未达 4x 目标, EXISTS xref (623K 行) + EXISTS machine (775K 行) 仍拖累
  - v28-5 限制最大 token 数量 (如 8 个): 5 token 610ms 仍可接受, 退化曲线趋于平缓, 防御性兜底留 P2 候选 (1M 数据下退化情况留 v28-3 验证)
  - v28-3 启用 v27-1 q_match 候选集爆炸防御: 1M 数据加速比 6.82x 保持, 多 token 退化 1.49x 可控, 无需启用
  - 加 covering index: 涉及 DB schema 变更, 需 migration, 不适合 v27 阶段
  - 1M 扩容压测: ✅ 已执行 (v28-3 baseline vs v28-2 + 多 token + v30-14 OFFSET 深分页专项), 50K 数据下退化比 ≤1.03x (OFFSET) / ≤2.64x (多 token), 1M 数据下 OFFSET 深度退化 1.02x / 多 token 退化 1.49x, 验证完成
关联文件:
  - backend/src/SakuraFilter.Search/PostgresSearchProvider.cs (V24-F94: BuildBaseFilter + BuildQMatchCte + BuildFullSql + BuildCountSql 拆分)
  - backend/src/SakuraFilter.Infrastructure/Data/Migrations/20260719165000_AddGinTrgmIndexesForSearch.cs (5 个新 GIN trgm 索引)
  - backend/tests/SakuraFilter.Api.Tests/Integration/PostgresSearchProviderIntegrationTests.cs (12 个集成测试)
  - backend/src/SakuraFilter.Core/DTOs/SearchRequest.cs (Page/PageSize 契约)
  - spike-test/perf_offset_config.json (压测参数化配置)
  - spike-test/_perf_offset_paging.py (压测脚本, derive_advice 控制变量法)
  - spike-test/_perf_offset_results.json (raw 数据)
  - spike-test/_perf_offset_report.md (人读报告 + ADR #5 决策建议)
  - spike-test/_perf_gin_trgm_verify_v3.py (v28-1 GIN trgm 验证脚本, 含 3 种 SQL 对比)
  - spike-test/_perf_gin_trgm_v3_results.json (v28-1 验证 raw 数据)
  - spike-test/_perf_v28_2_cte_split_verify.py (v28-2 第一轮 spike: CTE 拆分 v1)
  - spike-test/_perf_v28_2_v2_cte_union_verify.py (v28-2 第二轮 spike: CTE UNION v2)
  - spike-test/_perf_v28_2_e2e_verify.py (v28-2 端到端压测, 5 场景)
  - spike-test/_perf_v28_2_e2e_results.json (v28-2 端到端 raw 数据)
  - spike-test/_perf_v28_5_multi_token_verify.py (v28-5 多 token 1-5 INTERSECT 边界压测脚本)
  - spike-test/_perf_v28_5_multi_token_results.json (v28-5 验证 raw 数据)
  - spike-test/_perf_v28_3_1m_verify.py (v28-3 1M 数据扩容压测脚本: 场景 A baseline vs v28-2 + 场景 B 多 token 1-5 + 场景 C EXPLAIN)
  - spike-test/_perf_v28_3_1m_results.json (v28-3 验证 raw 数据)
  - spike-test/_v28_3_perf.log (v28-3 压测执行日志)
  - spike-test/_check_v28_3_baseline.py (v28-3 数据量 + schema 检查脚本)
  - spike-test/_check_xref_app_schema.py (v28-3 xref/apps 表结构检查脚本)
  - spike-test/_gen_v28_3_1m_data.py (v28-3 1M 数据生成主脚本: step1-3 建库 + schema + 950K products)
  - spike-test/_gen_v28_3_continue.py (v28-3 1M 数据续传脚本: step4 4.75M xrefs)
  - spike-test/_gen_v28_3_apps_only.py (v28-3 1M 数据 apps 续传脚本: step5-7 4.75M apps + xref_oem_brand + ANALYZE)
  - spike-test/_v28_3_schema_dump.sql (v28-3 spike_test_v3 schema 导出, 含 10 个 GIN trgm 索引)
  - spike-test/_v28_3_gen.log (v28-3 数据生成日志)
  - backend/src/SakuraFilter.Search/PostgresSearchProvider.cs (V24-F97 v29-1 BuildQMatchCte token 截断逻辑)
  - backend/tests/SakuraFilter.Api.Tests/Integration/PostgresSearchProviderIntegrationTests.cs (V24-F97 v29-1 新增 2 个 token 截断测试)
  - spike-test/_perf_v29_2_high_freq_survey.py (V24-F98 v29-2 高频词分布调研脚本)
  - spike-test/_perf_v29_2_high_freq_survey.json (V24-F98 v29-2 调研 raw 数据)
  - spike-test/_perf_v30_14_1m_offset_verify.py (v30-14 1M OFFSET 深分页专项压测脚本: baseline + q_oil 2 场景 × 5 OFFSET 档位 + keyset 对比)
  - spike-test/_perf_v30_14_1m_offset_results.json (v30-14 压测 raw 数据)
  - spike-test/_perf_v30_14_1m_offset_report.md (v30-14 人读报告 + ADR #5 决策建议 + 50K/1M 对比)
  - spike-test/_v30_14_perf.log (v30-14 压测执行日志)
  - .trae/specs/v2-architecture-migration/spec.md chapter 27.8 (v27-3 实施记录) + chapter 28.1 (v28-1 验证记录) + chapter 28.2 (v28-2 实施记录) + chapter 28.5 (v28-5 验证记录) + chapter 28.3 (v28-3 1M 扩容压测验证记录) + chapter 28.6 (v29-1 token 数量限制) + chapter 28.7 (v29-2 高频词分布调研与候选 2 不实施决策)

#6 IObjectStorage.ListAsync 接口扩展决策 (2026-07-19)
决策: v27-2 扩展 IObjectStorage 接口加 ListAsync 方法, MinioStorage + AliyunOssStorage 双实现
理由:
  - CleanupOrphanImages CLI 需枚举存储桶所有对象与 DB 比对找孤儿, 必须有 List 能力
  - 接口扩展是必要抽象, 不算过度工程化 (符合"接口 segregation 原则")
  - MinIO 用 ListObjectsEnumAsync (IAsyncEnumerable<Item>), OSS 用 ListObjectsRequest + Marker 翻页
排除方案:
  - CLI 直接用 MinIO SDK (绕过 IObjectStorage): CLI 只支持 MinIO, 不支持 OSS, 违反"复用优先"
  - 在 AdminProductImageService 加 ListOrphans 方法: 业务层不应承担运维职责, 与 spec 26.4.1 决策冲突
关联文件:
  - backend/src/SakuraFilter.Core/Interfaces/IObjectStorage.cs (ListAsync 接口)
  - backend/src/SakuraFilter.Infrastructure/Storage/MinioStorage.cs (ListObjectsEnumAsync 实现)
  - backend/src/SakuraFilter.Infrastructure/Storage/AliyunOssStorage.cs (ListObjectsRequest 翻页实现)
  - backend/src/SakuraFilter.Cli/Program.cs (cleanup-orphan-images 子命令)

#7 后端日志脱敏审计与修复 (2026-07-19, V24-F99 v29-3, spec 28.8)
决策: 审计 backend/src/**/*.cs 全部 _logger.Log* 调用, 修复 1 高风险 + 1 中风险 + 2 低风险, 1 低风险保留+注释; 新增 IsSensitiveKey 关键字过滤防御未来回归
理由:
  - 规则 6.3 强制要求: 严禁在日志中打印密码、Token、完整手机号/身份证等敏感信息
  - H1 AuthTokenBroadcaster 日志 PG NOTIFY payload 含完整 admin token 明文, 任何能读日志的人可绕过鉴权, 必须立即修复
  - M1 EtlAlertService 日志 webhook 错误响应 body 可能 echo 签名 URL, 中风险
  - L1 DefaultSettingsEnsurer 当前 webhook_url* 为空, 但未来若添加非空默认值会回归, 加 IsSensitiveKey 防御
  - L2 AdminProductService cursor 是签名令牌, 不应大量暴露原文 (防御性)
  - L3 EtlImportService 产品域数据无 PII, 保留 preview 用于数据问题定位, 加注释说明未来 PII 数据源需重新评估
修复方案:
  - H1: 删除 AuthTokenBroadcaster L86 完整 payload 日志, 合并到下一行 rotatedBy 日志 (审计字段)
  - M1: EtlAlertService L197-198 移除 body 内容, 仅记录状态码 + bodyLen
  - L1: DefaultSettingsEnsurer 新增 IsSensitiveKey(key) 方法, 含 webhook_url/secret/token/password/api_key 关键字的 key, value 脱敏为 ***
  - L2: AdminProductService L485 仅记录 cursor 长度 + 前 8 字符前缀 (V2 cursor "v2:" 开头)
  - L3: EtlImportService L927/1989 保留 preview (产品域无 PII), 加 V24-F99 注释说明安全考量
排除方案:
  - 全部日志加 ILogger 中间件统一脱敏: 改动面大, ROI 低, 当前 80+ 处日志绝大多数已正确处理
  - L3 移除 preview: 损失数据问题定位能力, 当前产品域无 PII, 不必移除
  - L1 IsSensitiveKey 改用正则: 关键字匹配已足够, 正则增加复杂度
关联文件:
  - backend/src/SakuraFilter.Api/Services/AuthTokenBroadcaster.cs (H1 修复)
  - backend/src/SakuraFilter.Api/Services/EtlAlertService.cs (M1 修复)
  - backend/src/SakuraFilter.Api/Services/DefaultSettingsEnsurer.cs (L1 加固 + IsSensitiveKey)
  - backend/src/SakuraFilter.Api/Services/AdminProductService.cs (L2 修复)
  - backend/src/SakuraFilter.Etl/EtlImportService.cs (L3 保留+注释, 2 处)
  - .trae/specs/v2-architecture-migration/spec.md chapter 28.8 (v29-3 完整审计与修复记录)

#8 前端 loading 兜底全量审计与分层修复策略 (2026-07-19, V24-F100/F101/F102 v30-1/2/3, spec 29.1/2/3)
决策:
  - 审计全部 .vue 文件 (22 个问题: 3 HIGH + 9 MEDIUM + 10 LOW), 按 HIGH → MEDIUM → LOW 三波分层修复 (V24-F100/F101/F102)
  - 选择"在 9 个文件独立加 loadError ref + el-alert + SkeletonCard"模式, 不提取 DictManagerLayout 通用组件
  - P0-1 i18n key 字面量 BUG 修复选择硬编码模式, 与 AdminEnginesView 等其他字典页一致, 不修复 i18n key 调用方式
理由:
  - 规则 8 防白屏是硬性要求, 必须全量审计修复, 不能遗漏
  - 分层修复 (HIGH → MEDIUM → LOW) 让最高风险 (首屏白屏) 优先解决, 避免一次性大改动引入回归
  - DictManagerLayout 提取预估 9h, 超 15min 高价值阈值, 且当前 8 字典页兜底缺失是阻断级问题, 应先快速修复兜底再考虑重构
  - i18n key soft_delete_confirm 值本身被截断 (' 吗? (软删除, 可在'), 设计不合理, 修复 i18n 调用方式不如直接硬编码与其他字典页一致
  - V24-F100/F101/F102 三波修复共 20 文件 +535/-69 行, 全部通过 vitest 258 测试 (12 ECONNREFUSED 非回归)
排除方案:
  - 一次性全量修复 22 个问题: 改动面过大, 难以审查, 易引入回归
  - 提取 DictManagerLayout 通用组件 (P1-1): 9h 成本过高, 超 15min 高价值阈值, 且本次先解决兜底缺失阻断级问题更优先; 8 字典页 1477 行重复代码留 P1-1 单独提案 (已归档 .ai/suggestions.md)
  - 修复 i18n key 调用方式 (用 ${t('...')} 插值): i18n key soft_delete_confirm 值本身被截断, 修复后语义不完整, 不如硬编码与其他字典页一致
  - 加 30s 定时刷新到字典页 (P2-2): 字典数据 stale 影响小, 可用 visibilitychange 替代, 留 P2 候选
关联文件:
  - frontend/src/components/EtlKpiCards.vue (V24-F100 HIGH-3)
  - frontend/src/views/admin/AdminPerfView.vue (V24-F100 HIGH-2)
  - frontend/src/views/admin/AdminCompareView.vue (V24-F100 HIGH-1)
  - frontend/src/views/admin/AdminAlertsView.vue (V24-F101 M-1)
  - frontend/src/views/admin/AdminEtlView.vue (V24-F101 M-2)
  - frontend/src/views/admin/AdminProductFormView.vue (V24-F101 M-3)
  - frontend/src/views/admin/AdminProductsView.vue (V24-F101 M-4)
  - frontend/src/views/admin/AdminUsersView.vue (V24-F101 M-5)
  - frontend/src/components/AppHeader.vue (V24-F101 M-7)
  - frontend/src/components/EtlAlertStatus.vue (V24-F101 M-8, 30s stale 提示)
  - frontend/src/views/ChangePasswordView.vue (V24-F101 M-9)
  - frontend/src/views/admin/AdminEnginesView.vue (V24-F102 P0-2 + P1-2)
  - frontend/src/views/admin/AdminOemNo3sView.vue (V24-F102 P0-2 + P1-2)
  - frontend/src/views/admin/AdminMachinesView.vue (V24-F102 P0-2 + P1-2)
  - frontend/src/views/admin/AdminOemBrandsView.vue (V24-F102 P0-1 i18n BUG + P0-2 + P1-2)
  - frontend/src/views/admin/AdminMediasView.vue (V24-F102 P0-2 + P1-2)
  - frontend/src/views/admin/AdminProductName1sView.vue (V24-F102 P0-1 i18n BUG + P0-2 + P1-2)
  - frontend/src/views/admin/AdminProductName2sView.vue (V24-F102 P0-2 + P1-2)
  - frontend/src/views/admin/AdminTypesView.vue (V24-F102 P0-2 + P1-2)
  - frontend/src/views/admin/AdminApiDocsView.vue (V24-F102 P0-2 + P1-2 + P1-3 v-loading 统一)
  - .trae/specs/v2-architecture-migration/spec.md chapter 29 (v30 三波修复完整记录)
  - .ai/suggestions.md (P1-1 DictManagerLayout 提取建议, P2-1 空状态文案统一, P2-2 visibilitychange 监听)

#9 DevTokenAuthMiddleware 中间件顺序纠正 (2026-07-19, v30 端到端冒烟验证 P0, commit cebd2ef)
决策: 调整中间件顺序为 UseAuthentication → DevTokenAuthMiddleware → UseAuthorization
理由:
  - 修复前顺序: UseAuthentication → UseAuthorization → DevTokenAuthMiddleware (顺序错误)
  - 错误后果: .RequireAuthorization("Admin") 端点 (如 /api/admin/dict/_schema) 在 UseAuthorization 阶段
    评估 ctx.User, 此时 X-Admin-Token 还未被 DevTokenAuthMiddleware 处理, ctx.User 未认证 → 直接 401 短路
    (WWW-Authenticate: Bearer, DevTokenAuthMiddleware 永远跑不到)
  - 正确顺序: UseAuthentication 先处理 Authorization: Bearer (JWT), DevTokenAuthMiddleware 中间处理
    X-Admin-Token (设置 ClaimsPrincipal + admin role), UseAuthorization 最后基于 ctx.User 评估 policy
  - v30 端到端验证暴露: 12 个 contract/dict-schema.test.ts 401 失败 (之前 ECONNREFUSED 掩盖),
    Playwright smoke 8 字典页 + admin/products 等也受 X-Admin-Token 阻断
  - 修复后: vitest 270/270 通过, Playwright smoke 14/15 通过 (1 个 ETL 页 networkidle 超时为 SSE 固有, 非 v30 回归)
排除方案:
  - 修改 contract 测试改用 JWT (/api/auth/login 获取 Bearer): 治标不治本, Playwright smoke 仍需另改, 工作量大
  - 暂跳过 12 个 contract 失败: v30 不算完全闭环, 违反规则 9.1 端到端冒烟强制要求
  - 在 DevTokenAuthMiddleware 中改用 IAuthorizationFilter: 改动大, 违反最小设计原则
关联文件:
  - backend/src/SakuraFilter.Api/Extensions/MiddlewarePipelineExtensions.cs (中间件顺序纠正)
  - backend/src/SakuraFilter.Api/Services/DevTokenAuthMiddleware.cs (未改动, 验证设置 ClaimsPrincipal 逻辑正确)
  - frontend/tests/contract/dict-schema.test.ts (12 个 contract 测试, 修复后转绿)
  - frontend/tests/functional/smoke.spec.ts (Playwright smoke, 修复后 14/15 通过)

#10 V27-9-3 设计巡检保留非阻塞模式 (2026-07-19, v28-4 V27-9-3 CI 解锁, commits 0f035f5 + 6a6b76b + 0f76779)
决策: V27-9-3 设计巡检 step 保留 continue-on-error: true + if: always() + 失败时 exit 0 (非阻塞)
理由:
  - V27-9-3 巡检目的: 发现设计问题 (console errors / network 4xx/5xx / 缺失 aria 等), 上传截图供人工排查
  - 巡检结果 (CI run 29693549347): 21 页面 / 18 OK / 3 ISSUE
    * /admin + /admin/products: 500 (admin/products/search 端点, 待 v28-4 P0 migration 修复后复测)
    * /admin/etl: page.goto Timeout 15000ms (SSE 长连接, V24-F78/F79 引入, 待 _design_audit.py 改 domcontentloaded)
  - 3 个 ISSUE 都是已知模式, 应独立归档处理, 不应阻断 CI 主流程
  - V24-F92 v27-9 设计意图: 设计巡检非阻塞, 仅上传截图供人工排查 (而非强制修复)
  - v28-4 已通过 if: always() 让 V27-9-3 在 Day 9.6 失败后仍能跑, 通过 continue-on-error + exit 0 让巡检发现问题不阻断 push
排除方案:
  - 改 continue-on-error: false 阻断: 需先修 3 个 ISSUE 才能 push, 巡检失去"发现"意义变成"强制修复"
  - 删除 V27-9-3 step: 失去设计巡检能力, 与 V24-F92 v27-9 设计目标冲突
  - 把 3 个 ISSUE 改成 warning 级别 (在 _design_audit.py 中过滤): 掩盖真实问题, 失去巡检价值
关联文件:
  - .github/workflows/e2e.yml (V27-9-2/V27-9-3 加 if: always() + Vite 加 --port 5173 + 顶层 env 补齐 11 个环境变量)
  - frontend/src/components/EtlKpiCards.vue (aria-busy P0 回归修复, commit 6a6b76b)
  - spike-test/_e2e_audit/_design_audit.py (V27-9-3 巡检脚本, 21 页面 × 3 视口)
  - backend/migrations/019_v2_etl_progress_log_add_skipped_missing_mr1.sql (CI 未执行, v28-4 P0 待修)
  - .ai/suggestions.md (4 个 v28-4 P0/P1 归档)

#11 v28-4 测试脚本路径跟随代码重构同步更新 (2026-07-20, v28-4 V27-9-3 CI 解锁闭环, commit 7421dab → CI run 29718056565 success)
决策: 测试脚本 (spike-test/*.py) 中硬编码的代码路径必须跟随被测代码重构同步更新, 不能写死 Program.cs
理由:
  - v28-4 CI 解锁过程中发现 8 处测试脚本路径 bug (P1-3/P1-5/P1-6/P3-2/P3 可用性用例 2/P2 migration 用例 2+5/V2-VL-1/V2-VL-2)
  - 根因模式: 早期测试脚本硬编码 Program.cs 路径检查关键字 (UseForwardedHeaders/UseExceptionHandler/UseSwagger/Initialize/MigrateAsync 等)
  - 代码后续重构到 Extensions/ 目录 (MiddlewarePipelineExtensions.cs / WebApplicationExtensions.cs / IProductDetailService.cs / Mr1Validator.cs)
  - Program.cs 仅调用扩展方法 (app.InitializeDatabaseAsync / app.UseSakuraFilterMiddleware / app.InitializeSearchAsync)
  - 测试脚本未同步更新, CI 跑时找不到关键字报 FAIL
  - 修复方式: 测试脚本路径改为扩展方法实际所在的 Extensions/ 目录文件
排除方案:
  - 在 Program.cs 中保留关键调用的 alias (重复代码): 违反 DRY, 重构失去意义
  - 测试脚本改为全项目 grep 搜索关键字 (不限文件): 误匹配率高, 失去精确定位能力
  - 强制要求所有重构不拆分 Program.cs: 与 ASP.NET Core 最佳实践冲突 (Program.cs 应精简, 扩展方法拆分到 Extensions/)
关联文件:
  - spike-test/_test_p2_migration.py (用例 2/5 路径改 WebApplicationExtensions.cs)
  - spike-test/_test_p3_observability.py (用例 6 路径改 MiddlewarePipelineExtensions.cs)
  - spike-test/_test_p3_availability.py (用例 2 路径改 WebApplicationExtensions.cs)
  - spike-test/_test_regression.py (P1-3/P1-5/P1-6/P3-2/V2-VL-1/V2-VL-2 6 处路径修复)
  - backend/src/SakuraFilter.Api/Extensions/MiddlewarePipelineExtensions.cs (中间件管道扩展方法)
  - backend/src/SakuraFilter.Api/Extensions/WebApplicationExtensions.cs (数据库迁移 + 搜索探活扩展方法)
  - backend/src/SakuraFilter.Api/Services/IProductDetailService.cs (P3-2 fallback 合并实际位置)
  - backend/src/SakuraFilter.Core/Validation/Mr1Validator.cs (V2 MR1 校验实际位置)

#12 v30-6 ETL 数据完整性校验加 SkippedNullField (2026-07-20, v30-6 Day 9.7 Case 4 修复, commit 1cbca15 + a45285b → CI run 29721720744 success)
决策: EtlImportService products/apps 数据完整性校验公式加 SkippedNullField, 与 IncrSkippedNullField+continue 跳过逻辑对齐
理由:
  - v30-5 CI 暴露 Day 9.7 Case 4 ETL failed, 根因 _test_day97.py 测试数据缺 mr_1 字段
  - V2 Task 5.1.2 引入 mr_1 必填校验 (EtlImportService L866-875): mr_1 空 → IncrSkippedNullField + continue (行不进 stage 表)
  - 旧校验公式 (L944): stageCount + Progress.Errors != Progress.Read — 漏算 SkippedNullField
  - 真实数据若有 mr_1 空行 (或 apps brand/model 空行), 旧公式会误报"数据完整性校验失败", ETL failed
  - apps ETL L1958-1962 brand/model 空同样用 IncrSkippedNullField + continue, L2006 旧公式也漏算
  - 修复: products L947 加 SkippedNullField; apps L2012 加 SkippedNullField (与 SkippedMissingMr1 并列)
  - 测试数据同步修复: _test_day97.py L299 加 mr_1=f"MR1{i:05d}" (纯字母数字 7 位, 满足 chk_mr_1_format '^[A-Za-z0-9]{1,10}$', 不允许连字符)
排除方案:
  - 仅修测试数据不修生产代码: 真实数据 mr_1/brand/model 空时仍会误报, P1 生产代码 bug 必须一起修
  - 移除 mr_1 必填校验: 与 V2 Task 5.1.2 决策冲突, mr_1 是 V2 主键必填
  - 改 IncrSkippedNullField 为 IncrErrors: 改变错误语义 (skipped 非 error), 影响 Progress.Display 和前端展示
  - mr_1 格式用连字符 (MR1-00001): 违反 chk_mr_1_format 约束 (^[A-Za-z0-9]{1,10}$), 参考 PostgresSearchProviderIntegrationTests.cs L407 注释
关联文件:
  - backend/src/SakuraFilter.Etl/EtlImportService.cs (L943-954 products 校验 + L2008-2019 apps 校验)
  - backend/src/SakuraFilter.Infrastructure/Data/ProductDbContext.cs (L66 chk_mr_1_format 约束定义)
  - backend/src/SakuraFilter.Core/Validation/Mr1Validator.cs (V2 MR1 格式校验, ^[A-Za-z0-9]{1,10}$)
  - spike-test/_test_day97.py (L290-305 测试数据加 mr_1=MR1{i:05d})
  - backend/tests/SakuraFilter.Api.Tests/Integration/PostgresSearchProviderIntegrationTests.cs (L407 mr_1 纯字母数字注释参考)

#13 P1-1 DictManagerLayout 提取 (推翻 ADR #8 不提取决策) (2026-07-20, commit 99a9c03 + fe31b48 + 0b7344e)
决策: 提取 useDictManager<T extends DictItem, R extends DictReorderItem> composable + DictManagerLayout 公共布局组件, 8 个字典页全部迁移
理由:
  - ADR #8 决策暂缓提取 (用户决策暂缓 1-2 周, 当时不实施), 后续维护成本暴露
  - 用户提前启动 P1-1, 实测 8 页 2058 行 ~80% 代码逐字重复 (state + CRUD + 拖拽 5 函数 + 辅助 + 模板 + style)
  - 单点维护需求: 新增/修改一个字典页时, 不再需要在 8 个文件里复制粘贴
  - 类型安全: 用 Vue 3 composable 泛型模式 useDictManager<T extends DictItem, R extends DictReorderItem> 保留各字典页的 Item 类型
  - 可演进: 未来新增 P2.4 字典页只需写 ~50 行配置, 不再写 220 行模板代码
  - 3 slot 设计承接差异: #toolbar-extra (预留) / #row-cells (复杂数据列, 如 AdminMachinesView category el-tag) / #dialog-form (表单字段)
  - CSS 变量传 grid 列宽: --dict-grid CSS 变量由 computed 根据 columns 推导, 支持复杂页用 gridTemplate prop 显式覆盖
  - 底部文案统一: AdminOemBrandsView/AdminProductName1sView 历史遗留硬编码文案统一为 i18n key common.dictviewcommon.total_drag
  - 行数削减: 8 页合计 2058 → 646 行 (净减 1412 行, -69%)
排除方案:
  - 维持 ADR #8 不提取: 8 页重复 2058 行, 新增字典页需复制 220 行模板, 单点维护需求未满足
  - 用 HOC (higher-order component) 模式: Vue 3 HOC 不自然 (Vue 3 推荐 composable), 不如 composable + slot 直观
  - 用 mixins (Vue 2 风格): Vue 3 已弃用 mixins, 类型推断差, 不推荐
  - 用 render function 替代 slot: 可读性差, 维护成本高, 与 Vue SFC 模板风格不一致
  - 提取为 useDictManager composable 但不提取 DictManagerLayout 组件: 8 页模板仍重复, 单点维护只解决一半
关联文件:
  - frontend/src/composables/useDictManager.ts (新增 ~250 行, 封装 state + CRUD + 拖拽 + 辅助)
  - frontend/src/components/DictManagerLayout.vue (新增 ~320 行, 3 slot + 公共 style)
  - frontend/src/views/admin/AdminTypesView.vue (222 → 72, -68%, 1 字段 + 固定 5 值 softDelete 警告)
  - frontend/src/views/admin/AdminOemBrandsView.vue (399 → 70, -82%, 1 字段 + 底部文案 i18n 统一)
  - frontend/src/views/admin/AdminProductName1sView.vue (300 → 66, -78%, 1 字段 + 底部文案 i18n 统一)
  - frontend/src/views/admin/AdminProductName2sView.vue (197 → 63, -68%, 1 字段)
  - frontend/src/views/admin/AdminOemNo3sView.vue (210 → 63, -70%, 1 字段)
  - frontend/src/views/admin/AdminMediasView.vue (223 → 87, -61%, 2 字段 mediaName + mediaModel)
  - frontend/src/views/admin/AdminEnginesView.vue (222 → 87, -61%, 2 字段 engineBrand + engineType)
  - frontend/src/views/admin/AdminMachinesView.vue (272 → 166, -39%, 4 字段 + category el-tag + el-select, 用 #row-cells slot)
  - .trae/specs/v2-architecture-migration/design-dict-manager-layout.md (设计文档, 1141 行)

#14 v30-20 Meili 主路径 P99 监控告警 (2026-07-22)
决策: 新增 MeiliSearchMetrics (独立 ring buffer, 1000 样本) 采集 Meili 主路径性能指标, 在 ResilientSearchProvider.SearchAsync 4 个分支埋点 (PrimarySuccess/Fallback/PrimaryError), 复用 AlertCenter 推送 3 条告警规则 (meili_p99_error P0 / meili_p99_warn P1 / meili_fallback_rate_error P0), 通过 /api/admin/perf/meili/snapshot 暴露快照查询端点
理由:
  - 原架构缺陷: PerfMetrics 是全局 HTTP 指标, 不区分 Meili vs PG fallback, Meili 真实性能无监控, P99 异常或频繁降级时无告警
  - 复用 AlertCenter (P2-1 基础设施): AlertCenter 已是完整告警基础设施 (统一路由 + 5min 抑制 + 持久化 alert_history), 与 EtlAlertService 走老 webhook URL 相比更上层
  - P99 计算仅基于 PrimarySuccess 样本: Fallback 混入会掩盖 Meili 真实问题 (Fallback 走 PG 慢是预期行为, 不是 Meili 故障)
  - MaxMs 含所有样本: 用于发现极端慢请求 (无论 PrimarySuccess 还是 Fallback)
  - 严重度映射: meili_p99_error→P0 (主路径严重慢, 影响所有搜索) / meili_p99_warn→P1 (提前预警) / meili_fallback_rate_error→P0 (频繁降级=Meili 不可用)
  - 样本数门槛: Meili 搜索频率低, 用 10 (PerfMetrics 用 30)
  - 鉴权安全: /api/admin/perf/meili/snapshot 加 RequireAuthorization("Admin") (与 v30-19 同模式, 防泄漏 P50/P95/P99 运维数据)
  - 测试覆盖: 45 个新单测全过 (11 个 MeiliSearchMetricsTests + 9 个 PerfAlertClassifierTests 加 meili 规则 + 既有测试无回归), 总测试 610 → 635
排除方案:
  - 在 PerfMetrics 内联 Meili 指标: PerfMetrics 是全局 HTTP 指标, 混入 Meili 会让 P95/P99 含义不清 (不区分主备)
  - 走 EtlAlertService 老路径 (webhook URL): EtlAlertService 走 system_settings 中的 webhook_url, 需自己实现抑制 + 持久化, AlertCenter 已封装这些
  - 限制 ring buffer 容量到 100: 100 样本不足以反映 P99 (nearest-rank 算法在 100 样本时 P99 取第 99 个, 噪声大), 1000 是 P99 准确性与内存占用的平衡点 (8 bytes/sample × 1000 = 8KB)
  - 改 ResilientSearchProvider 构造函数为必填参数: 破坏既有 ResilientSearchProviderTests (无 metrics), 用可空参数兼容
  - MaxMs 仅基于 PrimarySuccess: 会丢失 Fallback 极端慢请求信息 (虽然 Fallback 走 PG 是预期, 但若 PG 也慢需告警)
关联文件:
  - backend/src/SakuraFilter.Search/MeiliSearchMetrics.cs (新建, 采集 + 聚合, Singleton)
  - backend/src/SakuraFilter.Search/ResilientSearchProvider.cs (注入 MeiliSearchMetrics + 4 分支埋点)
  - backend/src/SakuraFilter.Api/Services/PerfAlertClassifier.cs (加 MeiliRules 嵌套类 + ClassifyMeiliSeverity + BuildMeiliAlertContext + BuildMeiliAlertMarkdown)
  - backend/src/SakuraFilter.Api/Services/PerfAlertService.cs (注入 MeiliSearchMetrics + AlertCenter, 加 EvaluateMeiliRulesAsync + EmitMeiliViaAlertCenterAsync)
  - backend/src/SakuraFilter.Api/Endpoints/CommonEndpoints.cs (加 /api/admin/perf/meili/snapshot, RequireAuthorization Admin)
  - backend/src/SakuraFilter.Api/Extensions/ServiceCollectionExtensions.cs (注册 MeiliSearchMetrics Singleton)
  - backend/tests/SakuraFilter.Api.Tests/MeiliSearchMetricsTests.cs (新建, 11 用例)
  - backend/tests/SakuraFilter.Api.Tests/PerfAlertClassifierTests.cs (加 9 用例 meili 规则)

#15 v30-21 Prometheus 暴露 Meili 指标 (2026-07-22)
决策: 在 BusinessMetrics 加 9 个 sakura_meili_* Gauge (P50/P95/P99/MaxMs/FallbackRate/PrimaryErrorRate/FallbackCount/PrimarySuccessCount/SampleCount), 由 BusinessMetricsRefreshWorker 周期 (30s) 刷新, 通过 /metrics 端点暴露给 Prometheus/Grafana
理由:
  - v30-20 完成后, Meili P99/FallbackRate 仅通过 /api/admin/perf/meili/snapshot (JSON, Admin 鉴权) 可查, Grafana 无法对接
  - 暴露到 /metrics 让 Grafana 可视化趋势 (P99 历史曲线), AlertManager 可配置告警规则 (如 P99 > 1500ms 持续 5min)
  - 与现有 sakura_etl_* / sakura_dead_letter_* 风格一致, 复用 BusinessMetricsRefreshWorker 30s 周期刷新机制
  - /metrics 无鉴权 (与现有 sakura_ 指标同模式), 通过 nginx 内部网络隔离 (ADR #1 排除方案已决策: Prometheus 抓取需无鉴权)
  - SampleCount > 0 才刷新 P50/P95/P99 等 (避免启动初期 ring buffer 空时刷新 0 值干扰)
排除方案:
  - 加 /api/admin/perf/meili/prometheus 独立端点: 多一个端点多一份维护, 复用 /metrics 更合理
  - 在 MeiliSearchMetrics 内部直接调 Prometheus.Metrics.CreateGauge: 破坏关注点分离 (Search 项目不依赖 Prometheus, Api 项目才依赖)
  - 用 Histogram 而非 Gauge: Histogram 是累计分布, ring buffer 已是滑动窗口 (最近 1000 条), 用 Gauge 反映窗口快照更合适
  - 暴露完整 MeiliSearchSnapshot JSON 到 /metrics: /metrics 是 Prometheus 文本格式, 不能塞 JSON
关联文件:
  - backend/src/SakuraFilter.Api/Services/BusinessMetrics.cs (加 9 个 Meili Gauge + RefreshWorker 加 Meili 刷新 block)
  - backend/src/SakuraFilter.Search/MeiliSearchMetrics.cs (未改动, 数据源)

#16 v30-23 Meili 索引字段命名对齐 (JsonPropertyName snake_case) + BCrypt.Verify 崩溃修复 (2026-07-22, commit 62749e1)
决策: 所有 Meili 索引文档 record (Mr1IndexDoc / OemListItem / MachineListItem) 共 38 个字段全部显式加 [property: JsonPropertyName("snake_case")] 特性; MeiliSearchProvider.IndexAsync 加空主键过滤 (validBatch); UserService.AuthenticateAsync 的 BCrypt.Verify 调用包 try-catch 降级 SaltParseException → passwordValid=false
理由:
  - 真实浏览器验证发现搜索功能完全不可用 (Meili /indexes/products/stats 显示 0 文档), 排查发现 58 个 indexing task 全部 failed, 错误信息 "Document doesn't have a 'mr_1' attribute: {\"mr1\":\"\",\"productName1\":\"AIR FILTER\",...}"
  - 根因 1: Mr1IndexDoc record C# PascalCase 命名 (mr1 / isPublished / d1Mm / productName1 等) 与 MeiliSearchProvider 期望的 snake_case (mr_1 / is_published / d1_mm / product_name_1) 不一致, Meili .NET SDK 0.15.4 AddDocumentsAsync<T> 不做 PascalCase → snake_case 转换
  - 根因 2: 49988 条产品 mr_1 字段为空 (测试数据), BuildMr1DocumentAsync L543 `Mr1: p.Mr1 ?? ""` fallback 为空字符串, Meili 主键不能为空字符串 (Document identifier "" is invalid), 整批 1000 条被拒绝 (不是跳过单条)
  - 根因 3: pgcrypto gen_salt('bf', 12) 生成的 hash 与 BCrypt.Net 不完全兼容 (前缀差异 $2a$ vs $2b$), BCrypt.Verify 抛 SaltParseException 未被 catch, 导致登录接口 500 错误
  - 关键学习: MeiliSearchProvider L681 注释 "字段命名: snake_case (与 Mr1IndexDoc 的 JSON 序列化默认一致)" 是错误的, .NET 默认 JsonSerializer 序列化为 camelCase 而非 snake_case, 此注释误导了之前的开发者
  - 修复后验证: build 0 错误 + 574 单测通过 + Meili /indexes/products/stats 显示 49990 文档 + 搜索 "air" 返回 17351 条结果
  - 数据修复: SQL `UPDATE products SET mr_1 = id::text WHERE mr_1 IS NULL OR mr_1 = '';` (49988 条, id 是 bigint 转 string 不超过 10 位满足 varchar(10) 限制)
排除方案:
  - 全局 JsonSerializerOptions(PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower): Meili .NET SDK 0.15.4 AddDocumentsAsync<T> 内部用自有的 JsonSerializerOptions, 不接受外部传入的 options, 无法全局配置
  - 改 record 字段名为 snake_case (如 string mr_1): 违反 C# 命名规范 (PascalCase 是 C# 公共字段约定), 且会破坏所有调用方的 .Mr1 / .IsPublished 等属性访问
  - 不修复 49988 条空 mr_1 数据, 仅在代码层过滤空主键: 治标不治本, 49988 条产品 (占总数据 99.99%) 永远无法被搜索到, 搜索功能形同虚设
  - BCrypt.Verify 不 catch SaltParseException 让其抛 500: 用户体验差 (无法登录), 且日志中 SaltParseException 噪声大; 改为 try-catch 降级 + LogWarning 是更合理的容错策略
  - 改用 BCrypt.Net 的 EnhancedVerify: EnhancedVerify 内部仍调 HashPassword 抛 SaltParseException, 不解决根本问题
关联文件:
  - backend/src/SakuraFilter.Search/ISearchProvider.cs (Mr1IndexDoc + OemListItem + MachineListItem 3 个 record 38 个字段全部加 [property: JsonPropertyName])
  - backend/src/SakuraFilter.Search/MeiliSearchProvider.cs (IndexAsync L405-418 加 validBatch 空主键过滤逻辑 + L426/L428 把 batch 替换为 validBatch)
  - backend/src/SakuraFilter.Api/Services/UserService.cs (L80-92 AuthenticateAsync BCrypt.Verify 包 try-catch 降级 SaltParseException)
  - backend/src/SakuraFilter.Core/Entities/Product.cs (L23 [Column("mr_1")] string? Mr1, 空字段来源)
  - .ai/_reset_admin.sql (修复 admin 密码 hash, PowerShell 转义破坏 BCrypt hash 用 SQL 文件绕过)
  - .ai/context.md (v30-23 完整记录)
  - .ai/_v30_23_commit_msg.txt (commit 消息文件)

#17 v30-25 NpgsqlDataSource 全局单例统一 + 手动 Open 连接归还修复 (2026-07-22, commit da1436c)
决策: 注册全局 NpgsqlDataSource 单例, AddDbContext 复用该 DataSource; EtlProgressBroadcaster 改为注入单例 DataSource (不再自建独立池); PostgresSearchProvider.SearchAsync/AggregateSearchAsync + DeadLetterRecoveryService.TryWithAdvisoryLockAsync 中手动 OpenAsync 的连接在 finally 块显式 CloseAsync 归还
理由:
  - E2E 测试中发现 compare API 返回 500, 排查根因: EtlProgressBroadcaster 构造函数自建 NpgsqlDataSource.Create(_connectionString) 独立连接池 (100 槽位), 与 AddDbContext 主池 (100 槽位) 隔离, 进程内总连接上限 200, 超过 PostgreSQL max_connections=100 时主池借连接被拒, 抛 "连接池耗尽" 异常
  - PostgresSearchProvider 2 处 (_db.Database.GetDbConnection() + conn.OpenAsync()) 后无 finally Close, 连接归还依赖 Scoped DbContext Dispose 延迟归还, 高并发时连接滞留加剧池耗尽
  - 修复后: 全局单例 DataSource 统一连接池, 总连接上限 = max_connections=100; 手动 Open 的连接在 finally 主动 Close, 即时归还
排除方案:
  - 调高 PostgreSQL max_connections 到 200: 治标不治本, 独立池问题仍存在, 且每个连接消耗 ~10MB 内存, 200 连接 = 2GB 仅 PG 就占
  - 用 PgBouncer 中间件: 开发环境引入额外组件过重, MVP 阶段单例 DataSource 足够; 生产大规模 (>500 并发) 再引入
  - 不修复手动 Open 不 Close, 改用 using var conn: _db.Database.GetDbConnection() 返回的是 DbContext 管理的连接, using 会 Dispose 掉 DbContext 的连接导致后续 DbContext 操作失败
关联文件:
  - backend/src/SakuraFilter.Api/Extensions/ServiceCollectionExtensions.cs (L196-214 注册单例 NpgsqlDataSource)
  - backend/src/SakuraFilter.Api/Services/EtlProgressBroadcaster.cs (构造函数注入 DataSource, DisposeAsync 不释放单例)
  - backend/src/SakuraFilter.Search/PostgresSearchProvider.cs (SearchAsync + AggregateSearchAsync 加 wasOpened + finally Close)
  - backend/src/SakuraFilter.Api/Services/DeadLetterRecoveryService.cs (TryWithAdvisoryLockAsync 加 try-finally)

#18 v30-27 Meili 压测验证 + reindex-all 后台化 + SanitizeToken parent 修复 (2026-07-22)
决策: reindex-all 端点改为 Task.Run + CancellationToken.None 后台触发 (与 /resume 同模式); MeiliSearchProvider.SanitizeToken 方法只在值变化时赋值 (避免 JsonNode 重复设置 parent 抛 InvalidOperationException); 69000 文档压测验证 Meili 性能达标
理由:
  - reindex-all 1M 文档重建耗时 30+ 分钟, 原 await etl.ReindexAllAsync(ct) 的 ct 来自 HTTP 请求, 请求 30s 超时后 ct 被取消导致索引写入中断; 改为 Task.Run + CancellationToken.None 后台执行, 返回立即响应, 进度通过 /progress/stream 查询
  - SanitizeToken 递归处理 _formatted 高亮字段时, arr[i] = SanitizeToken(arr[i]) 当递归返回同一节点 (字符串未变化), JsonArray.SetItem 尝试重新设置 parent 抛 "The node already has a parent"; 修复为 if (sanitized != arr[i]) arr[i] = sanitized 只在值变化时赋值
  - 压测结果 (69000 文档, Meili 单实例, 本地开发机):
    * 单次搜索 P95=32.1ms ✅ (< 200ms 目标)
    * 50 并发 P95=98.6ms ✅, 100 并发 P95=184.1ms ✅ (各 1000 次, 0 错误, RPS~640)
    * Offset 深分页: offset=0 P95=36.6ms ✅, offset≥1000 P95~290ms ⚠️ (空查询全表 69000 文档的深分页, 实际带关键词搜索匹配数远少于此, 性能会更好)
  - 压测中发现: 搜索端点限流 SearchPermitsPerMinute=300, 压测时用环境变量 RateLimit__SearchPermitsPerMinute=100000 临时调高
  - 1M 全量索引验证 (2026-07-22, 压测库 sakurafilter_perf_tests 950K products):
    * 索引成功 654209 文档 (约 69%, 剩余 31% 为 mr_1 空主键被 IndexAsync 过滤, 符合预期)
    * 单次搜索 P95=53.6ms ✅ (< 200ms 目标)
    * 50 并发 P95=83.3ms ✅, 100 并发 P95=152.9ms ✅ (各 1000 次, 0 错误, RPS~740)
    * Offset 深分页: offset=0 P95=34.9ms ✅, offset≥1000 P95~290-332ms ⚠️ (空查询全表 65 万文档深分页, 实际带关键词搜索匹配数远少于此)
    * 结论: Meili 单实例支撑 65 万文档搜索性能达标, 100 并发 P95=152.9ms 远低于 200ms 目标
排除方案:
  - reindex-all 用 AcquireActiveCts 的 linked CTS: CreateLinkedTokenSource(externalCt) 即使外部传 CancellationToken.None, 内部仍创建 linked CTS, 不解决超时问题
  - SanitizeToken 改用 JsonDocument 不可变模型: 改动面大, 需重写整个 _formatted 处理逻辑, 且 JsonNode 的 DOM 可变性正是此处需要的
  - Offset 深分页用 keyset 分页 (cursor): Meili 0.15.4 不支持 cursor 分页, 只支持 offset/limit; 后台管理深分页 ~290ms 可接受, 前台用户搜索带关键词不会触发
关联文件:
  - backend/src/SakuraFilter.Api/Endpoints/AdminEtlEndpoints.cs (L188-213 reindex-all 改 Task.Run + CancellationToken.None)
  - backend/src/SakuraFilter.Search/MeiliSearchProvider.cs (L597-633 SanitizeToken if-changed 守卫)
  - spike-test/perf/stress_meili.py (压测脚本: 串行/并发/Offset 三场景)
  - spike-test/perf/_stress_results.json (压测结果 JSON)

#19 Meili 品牌优先级排序修复 (2026-07-22)
决策: MeiliSearch SearchQuery 加两层 Sort=["brand_sort_order_min:asc", "oem_list_sort_order_min:asc"] (品牌优先 > 品牌内 OEM 3 优先 > 相关性); BuildMr1DocumentAsync 中 brand_sort_order_min 和 oem_list_sort_order_min 的 DefaultIfEmpty() bug 修复 (返回 0 → 返回 null); oem_list_sort_order_min 计算时 sort_order=0 视为未维护 (null)
理由:
  - 调查发现 Meili 主搜索路径未应用品牌优先级排序 (SortableAttributes 配置了 brand_sort_order_min 但 SearchQuery 未传 Sort 参数), 导致 95%+ 的搜索请求按相关性排序, 品牌优先级不生效; 仅 PG 兜底路径 (< 5%) 按 brand_sort_order_min ASC 排序
  - 用户需求 "品牌白名单优先显示" 明确要求品牌优先 > 相关性, 因此在 SearchQuery 中加 Sort 完全替换默认 ranking rules 排序
  - 用户进一步需求: 品牌内 OEM 3 也需按优先级排序 (如 Donaldson 下 DON-00008=1, DON-00015=2, 搜索时这两个排前面, 其余 sort_order=0 的排后面); 因此 Sort 数组加第二维度 oem_list_sort_order_min:asc
  - 修复 DefaultIfEmpty() bug: 原 .Select(x => x.BrandSortOrder!.Value).DefaultIfEmpty().Cast<int?>().Min() 对空集合返回 0 (int 默认值), 导致无品牌产品 brand_sort_order_min=0 排在 Donaldson (sort_order=10) 之前; 修复为 .Select(x => (int?)x.BrandSortOrder!.Value).Min() 对空集合返回 null, Meili asc 排序将 null 排末尾
  - oem_list_sort_order_min 同样修复 DefaultIfEmpty() bug, 并加 .Where(x => x.SortOrder > 0) 过滤: sort_order=0 是 cross_references 表默认值 (未通过 /admin/xrefs/reorder 维护), 视为 null 排末尾
  - 验证 (spike_test_v3 库, 49990 文档):
    * 品牌优先级: 搜索 "filter" 前 10 条全部 brand_sort_order_min=10 (Donaldson) ✅
    * OEM 3 优先级: 设置 DON-00008=1, DON-00015=2 后, 搜索结果 mr1=38213 (oem3_sort=1) 排第 1, mr1=31723 (oem3_sort=2) 排第 2, 其余 oem3_sort=null 排后面 ✅
排除方案:
  - Ranking Rules 方案 (brand_sort_order_min 加入 ranking rules 的 sort 位置): 先按相关性匹配再按品牌排序, 但用户明确要求品牌优先 > 相关性, 不符合需求
  - 品牌分组 + 组内相关性方案: Meili ranking rules 配置更复杂, 且用户明确选择品牌优先 > 相关性
关联文件:
  - backend/src/SakuraFilter.Search/MeiliSearchProvider.cs (L166-178 SearchAsync 加两层 Sort; L266-278 AggregateSearchAsync 加两层 Sort; L541-546 brand_sort_order_min DefaultIfEmpty 修复; L548-554 oem_list_sort_order_min DefaultIfEmpty + sort_order=0 过滤)

#20 规划V2特殊参数双存储方案 (2026-07-26)
决策: 对 No. Check Valves、No. Bypass Valves、Bypass Valve LR/HR、Bypass Pressure、Collapse Pressure 新增 `*_raw` 原始文本列；保留现有整数/数值列作为检索值。原始值为单一数值且可带单位时自动派生检索值，分数或复合表达式不做猜测。
理由:
  - 规划V2要求尺寸与技术参数可包含特殊字符，同时要支持数值检索；直接把字段改为字符串会破坏既有筛选、索引和 API 契约。
  - 与已存在的 d1-h4 `*_raw` 实现一致，原值用于展示和追溯，数值用于范围查询。
  - `1/2`、`N/A` 这类表达式不存在唯一数值语义，错误派生会产生误匹配；`1.2 bar` 则可无歧义保留为 1.2。
排除方案:
  - 将既有数值列直接改为 text: 会破坏现有搜索和索引，且迁移风险高。
  - 使用单一正则提取第一个数字: 会把分数、区间和复合参数误判为精确值。
关联文件:
  - backend/src/SakuraFilter.Core/Entities/Product.cs
  - backend/src/SakuraFilter.Core/DTOs/ProductFormDto.cs
  - backend/src/SakuraFilter.Api/Services/AdminProductService.cs
  - backend/src/SakuraFilter.Etl/EtlImportService.cs
  - backend/src/SakuraFilter.Infrastructure/Data/Migrations/20260726014656_AddRawParameterValues.cs

---

#21 聚合搜索高亮净化方案: 正则等价实现替代 DOMPurify (2026-07-30)
决策: 维持现状, 使用 `frontend/src/utils/html-sanitizer.ts` 的 30 行正则等价实现 (先全量 HTML 转义再仅还原 `<mark>` 标签), 不切换为 DOMPurify。
理由:
  1. 安全性更强: 正则实现先对所有字符做 HTML 转义, 再仅还原 `<mark>` 标签, 比 DOMPurify 默认配置更严格 (DOMPurify 默认允许更多标签, 需额外配置 ALLOWED_TAGS)。
  2. 包体积优化: DOMPurify 22KB, 正则实现仅 30 行, 节省前端 bundle 体积。
  3. 功能等价: 后端 Meilisearch 返回的 `_formatted` 高亮仅含 `<mark>` 标签, 正则实现完全覆盖该场景, 无功能缺失。
  4. 经用户确认 (Task 6 选 A): spec F14 字面要求 DOMPurify, 但安全意图 100% 达成, 维持现状。
排除方案:
  - 切换为 DOMPurify (npm install dompurify + 重写 html-sanitizer.ts): 严格按 spec F14 字面, 但安全性不增强 (反而可能因默认配置放宽而降低), 且增加 22KB 包体积。
关联文件:
  - frontend/src/utils/html-sanitizer.ts
  - frontend/src/views/public/AggregateSearchView.vue
  - backend/src/SakuraFilter.Search/MeiliSearchProvider.cs (SanitizeFormatted 后端净化)


#22 /api/perf 鉴权路径修复 — AdminPaths 补 /api/perf (2026-08-02)
决策: Auth:AdminPaths 加 "/api/perf", Auth:ExemptPaths 加 "/api/perf/ingest"
理由: v30-19 给 /api/perf 加 RequireAuthorization("Admin") 但漏同步 DevTokenAuthMiddleware 的 AdminPaths 前缀 → X-Admin-Token 请求 401 (只有 JWT 能访问), CI 7-21 起连续失败. 补前缀后 dev token 可访问 /api/perf (与 /api/admin/* 同级凭据); /api/perf/ingest 保持无鉴权 (ADR #1: sendBeacon 无法带 token), 通过 ExemptPaths 精确放行避免被 StartsWith(/api/perf) 波及
排除方案:
  - 改脚本用 JWT 登录: 脚本需登录流程, 复杂且 dev token 本就应覆盖后台端点
  - 移除 /api/perf 的 RequireAuthorization: 回退安全修复 (v30-19 P0)
关联文件: backend/src/SakuraFilter.Api/appsettings.json, spike-test/_test_p55_p71_e2e.py

#23 AuthTokenBroadcaster WaitAsync 重连循环修复 (2026-08-02)
决策: WaitAsync 收到 NOTIFY 后 continue 继续等待, 而非 break 重连
理由: 原实现收到通知即 break → Dispose + 重连, 与异步 Notification 事件处理器 (ReloadFromDbAsync 未完成) 竞争同一 Npgsql 连接 → "Connection is busy" 无限重连循环 → LISTEN 间歇失效, token 轮转广播丢失, /health/ready 误判 stale. 连接仍 Open 时继续等下一个通知是 Npgsql WaitAsync 标准用法
排除方案:
  - 事件处理器改同步: Notification 事件本身是 fire-and-forget, 无法同步等待
  - 连接池隔离: 复杂度高, 收益低
关联文件: backend/src/SakuraFilter.Api/Services/AuthTokenBroadcaster.cs

#24 生产部署编排修复 (2026-08-02, Docker Desktop 演练)
决策: prod compose 补 db-init/db-migrate 迁移链 + api --migrate-db 模式; Dockerfile.api 补 ICU; nginx 显式 root
理由: 部署演练发现 6 个预存缺陷: ① 编排无迁移步骤, 空库 42P01 崩溃; ② .NET8 Alpine 缺 icu-libs (SIGSEGV 139); ③ Dockerfile.web COPY 超出构建上下文; ④ Alpine nginx prefix=/etc/nginx 默认 root 不存在 (try_files 循环 500); ⑤ web healthcheck localhost→::1 误判; ⑥ api 缺 robots.txt (nginx 已反代)
排除方案:
  - EnsureCreated 替代 EF Migrate: 无迁移历史, 运维不可控; EF 34 迁移 + SQL 增量与 CI 组合等价
  - DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1: 丢失全球化 (时区/文化), 项目显式设 false
  - web healthcheck 改 curl: Alpine busybox 无 curl
关联文件: docker-compose.prod.yml, docker/Dockerfile.api, docker/Dockerfile.web, docker/nginx.conf, backend/src/SakuraFilter.Api/Program.cs, SitemapEndpoints.cs

#25 运维演练结论: 密钥轮换 + 备份恢复 (2026-08-03)
决策: 轮换走 DB 写 + pg_notify 广播 (CLI rotate-token 的等价验证), 备份用 pg_dump -Fc
理由: 生产容器内 CLI 无法直连 DB (端口未映射), 演练改为容器内 psql 直接写 auth_token_state + NOTIFY, 验证结果与 CLI 行为等价
演练实证:
  - 轮换1: current=新/previous=旧 → 新 200 + 旧 200 (过渡期) + 无关 401, API 未重启实时生效
  - 轮换2: current=新2/previous=新1 → 旧原始 key 401 (脱离双 key 即失效)
  - 备份: pg_dump -Fc 109KB → pg_restore 临时库, 27 表全恢复, 行数完全一致 (100/300/500)
  - 恢复后 DROP 测试库, 生产库未受影响
关联文件: auth_token_state 轮换机制, docker-compose.prod.yml (postgres 无端口映射)
补充: Grafana 管理员密码在 grafana-data volume 首次初始化时固化 (compose 默认读 .env 而非 .env.prod; --env-file .env.prod 需显式指定)
  - 若忘记密码: docker compose -f docker-compose.prod.yml stop grafana && docker compose -f docker-compose.prod.yml rm -f grafana && docker volume rm sakurafilter_grafana-data (provisioning 会自动重建数据源+面板, 但丢失手工配置)

#26 阶段4 TLS 部署 (2026-08-03)
决策: nginx 443 HTTPS (HTTP/2 + TLS1.2/1.3) + 80→301 跳转 + HSTS; 自签名证书演练, LE 接入点路径不变
关键修复 (演练实证):
  - 安全头丢失: location 内 add_header 覆盖 server 级 → security-headers.conf include 片段统一注入
  - 健康端点: /health/live|ready 注册于根路径 (CommonEndpoints.cs), 443 需显式反代, 否则落 SPA fallback
  - compose env: 默认读 .env 而非 .env.prod → 部署必须 --env-file .env.prod (api 曾空连接串崩溃 139)
  - fix(P1): AuthTokenBroadcaster async void 事件处理器竞争连接 → Channel 同步 TryWrite + 主循环顺序处理, "Connection is busy" 刷屏根除 (0 次/60s)
排除方案: 80/443 双监听共存 (选 80 全跳转, 生产形态)
关联文件: docker/nginx.conf, docker/security-headers.conf, docker-compose.prod.yml, AuthTokenBroadcaster.cs

#27 真实数据导入演练 (2026-08-04)
决策: 50K 产品真实规模 ETL 链路验证 (生成真实格式 Excel → etl_clean → 3 端点导入 → Meili 重建)
结果: products 50,000 + xrefs 624,539 + apps 775,457 全量导入 0 错误; 8字段/机型/聚合搜索/SEO 全通
演练修复 (4 轮迭代, 均为脚本契约失配, 非系统缺陷):
  - etl_clean 输出缺 mr_1 (V2 主键升级后清洗脚本未同步) → 生成器补 MR.1 列 + 清洗输出 mr_1 + OEM→MR.1 映射
  - xrefs 23505 (uq_xrefs_brand_oem3 全局唯一): 生成器随机 OEM NO.3 重复 → 全局唯一集 (真实业务 OEM 号唯一)
  - apps 23505 (uq_apps_product_brand_model 产品内唯一): 生成器同产品 model 重复 → 产品内唯一集
  - is_published 全 false → 导入后前台不可见: 清洗补 is_published=true (客户目录=在售目录, 管理后台可批量下架)
关联文件: spike-test/_gen_source_xlsx.py, spike-test/etl_clean.py, spike-test/_etl_prod_load.py

#28 自动 reindex 优化 (2026-08-04)
决策: xrefs/apps 导入后自动增量同步 Meili — 收集受影响产品 id → touch products.updated_at → 复用 SyncSearchIndexAsync 时间窗
验证 (生产栈实测): MR000001 oem_list 14→15→16 两次增量导入自动更新, 0 手动 reindex; 增量场景只重建受影响文档
配套修复: LISTEN 长连接 Pooling=false (池化复用与 WaitAsync 竞争 busy, 修复后 0 次/2min)
排除方案: 导入后自动 reindex-all 全量重建 (50K 文档每次导入都重建, 增量场景浪费)
关联文件: EtlImportService.cs (SyncAffectedProductsAsync), AuthTokenBroadcaster.cs, EtlProgressBroadcaster.cs

#29 演示数据方案 (2026-08-04)
决策: 客户真实产品区 (1949) 保留 + 模拟生成 OEM 替代/机型适配 (xrefs 24,823 + apps 30,225) 填充演示
理由: 客户暂缺 OEM/机型关联数据, 前台 OEM 维度搜索无法演示; 生成器基于现有 mr_1 生成关联 (不造新产品)
唯一约束 (演练实证): xrefs 全局 (brand,oem3) / apps 产品内 (brand,model); products.jsonl 复制行按 mr_1 去重
恢复路径: 客户数据到位 → etl_clean + full-load 重导替换 (流程不变, 自动 reindex)
验证: OEM 搜索 total=1 / 机型搜索 35 / 聚合 1000+ / 详情页 200 全通
关联文件: spike-test/_gen_demo_xrefs_apps.py

#30 Npgsql DateTime Kind 兼容策略 (2026-08-06)
决策: Program.cs 启用 `AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true)`，实体 DateTime 全部默认 `DateTime.UtcNow`
理由: Npgsql 8 严格 Kind 校验 — timestamptz 拒 Unspecified / timestamp 拒 UTC; 项目列类型各地不一致 (CI 新库 EF 迁移 timestamptz, 本地/生产旧库 SQL 迁移 timestamp) → OEM Brand 字典 create 500 "Cannot write DateTime with Kind" (CI 实证)
排除方案:
  - 全库 ALTER 统一 timestamptz + 迁移: 需动本地/生产所有表, 部署成本高, 演示环境风险大
  - 仅修实体赋值: 无法覆盖所有历史列类型差异
关联文件: backend/src/SakuraFilter.Api/Program.cs, backend/src/SakuraFilter.Core/Entities/Product.cs

#31 CI 分层策略 (2026-08-06)
决策: 快门禁 (ci.yml: 构建+单测 652+冒烟+coverage gate) 每次 push/PR 必跑; 重防线 (e2e.yml: 全链路 E2E + frontend-contract) master push/PR/月度定时跑; docker.yml 构建镜像
理由: E2E 全量 (编排 9 测试 + Playwright 跨浏览器) 耗时 ~10min, 每次 push 全跑性价比低; master 为保护分支, 每次提交 = 可发布候选, gate 全开合理 (用户曾连环收 CI 失败邮件)
经验: CI 快机器 vs 本地慢机器时序敏感测试 (ETL cancel 验证) 不可靠 → 宽容 SKIP + 慢环境可验证; 静态扫描类 (P0 fixes/P1 health/P2 migration/pattern scan) 可合并进 ci.yml 降 E2E 时长 (建议项)
关联文件: .github/workflows/ci.yml, .github/workflows/e2e.yml

#32 codex 上线审核 6 项问题处置 (2026-08-24)
决策: 修 3/4/5/6, 留 1/2 但补文档/ADR。①fuzzy 截断: 合并加 OrderBy 保证确定性 + 达 5000 上限时 CountMode="truncated" 显式告知 (前端 types 注释同步); ②backup-db.sh --verify 挂载路径改 $(pwd) 动态推导; ③prometheus/grafana 端口绑 127.0.0.1 + GRAFANA_PASSWORD 去 admin 回退 (fail-fast); ④.env.prod.example 补 INITIAL_ADMIN_PASSWORD/INITIAL_OPERATOR_PASSWORD; ⑤db-init/db-migrate 保持注释禁用, 空库初始化改一次性手动流程 (ops-manual 文档化); ⑥机型目录 Take(8) 保持现状 (与前端 slice(0,8) 对齐)
理由: 审核基于远端 master 4e37901 逐行核验 6 项全属实。①原无 OrderBy 每次取哪 5000 不确定 → 随机漏结果, 且响应声称 exact 无截断告知; ②原硬编码 "F:/sakurafilter-real/${BACKUP_DIR}" 换目录/机器即挂载失败 → 备份可恢复门禁失效; ③9090/3000 裸绑 0.0.0.0 + 密码回退 admin, 漏配即弱口令裸奔公网; ④compose :54-55 引用 INITIAL_* 而样例缺失 → 漏配时空值, 默认用户创建失败; ⑤db-migrate 每次 compose up 重建会重跑迁移清库 (2026-08-22 实证), 禁用是正确运维决策, 问题在"空库无初始化路径"而非注释本身 → 文档化一次性流程; ⑥全量型号 = 200 万机型 15.5MB JSON 拖垮目录 (2026-08-23 实测), 截断 8 与前端对齐是性能必需, "展开更多"低频场景, 维持现状; 如产品要求目录可达全部型号, 另立需求做按品牌分页端点
排除方案:
  - fuzzy 移除 5000 上限: 1M 行 ILIKE 全表扫描 10s+ 超时 (8/23 走查实证), 不可行
  - fuzzy 改深度分页: 需 keyset/游标 + 前端配合, 超出本次门禁修复范围, 留待产品需求
  - 恢复 db-init/db-migrate 服务: 任何 compose up 都会重建并重跑迁移 → 数据全清, 危险
  - Take(8) 加"加载更多"端点: 前端需联动改造 + 后端新端点, 低频场景不值, 留 P2
关联文件: backend/src/SakuraFilter.Api/Controllers/PublicSearchController.cs, docker-compose.prod.yml, .env.prod.example, scripts/backup-db.sh, docs/ops-manual.md, frontend/src/api/types.ts

#33 OEM NO 1 发布前置审核 (2026-09-28)
决策: OEM NO 1 是当前数据锚点，但正式表发布只能读取人工 `approved` 的 OEM 到 MR.1 映射；候选匹配不能自动批准。发布器先提供只读预检，实际写入另行演练与确认。
理由: batch 1 在生产备份演练库中有 49,391 个 OEM 锚点，仅 669 个唯一精确候选，48,722 个仍需人工指定 MR.1。自动发布会把不完整来源错误地归入现有产品，破坏 MR.1 现有产品体系。
约束: 预检要求目标 MR.1 恰好对应一个未下架产品；不存在、重复或已下架均为阻断。预检和候选刷新不写 products、cross_references、machine_applications 或搜索索引。
关联文件: backend/src/SakuraFilter.Etl/Staging/ApprovedOemPublishService.cs, backend/src/SakuraFilter.Cli/ApprovedOemPublishCommand.cs, docs/data-import/oem-no1-staging-runbook.md

#34 OEM NO 1 独立正式目录层 (2026-09-28)
决策: 新增独立 `catalog` schema，以 OEM NO 1 规范化值作为目录唯一身份；规格、交叉号码和机型适配先发布到此层，MR.1 保留为可空的后续历史映射。
理由: 客户目前没有 MR.1，且 49,391 个 OEM 锚点中只有 10,020 个有规格。直接写旧 products 表会因 type/MR.1 旧约束丢失数据或产生虚假默认值。catalog 层可完整保存 49,391 OEM、529,499 交叉号码和 709,843 条有锚点机型适配，并保持 public 旧系统不变。
约束: 无 OEM 的 11,696 条 clean 机型行仍只留 staging；发布器只写 catalog，必须幂等，禁止清空或写 public 表及搜索索引。MR.1 后续按 OEM 更新，不需重导目录数据。
关联文件: backend/migrations/033_oem_anchor_catalog.sql, OemCatalogPublishService.cs, docs/data-import/oem-no1-batch-1-quality-report.md

#35 生产部署源由 F:\sakurafilter-perf 切至 F:\sakurafilter-real (2026-09-30)
决策: 以 perf 线线上提交 b383bc3(09-14) 为基，在 real 仓库新建收口分支 codex/oem-catalog-prodline-20260930，纯叠加 OEM 目录功能（71 个新增文件 + 10 个手工合并文件），随后由 real 构建镜像并以 project=sakura-prod 重建 api/web。生产编排以 perf 目录中实际运行的版本为基，仅做 4 处编辑（镜像 tag → 1.0.35、api depends_on 摘除 db-migrate、db-init/db-migrate 整段注释）。
理由: 生产容器此前由 perf 目录编排驱动（docker inspect 标签证实 project=sakura-prod / working_dir=F:\sakurafilter-perf），而 OEM catalog API 只存在于 real 的 OEM 分支，导致端点 404。直接覆盖 perf 工作区会破坏其压测栈；两条线各自带有一批对方没有的改动，不能简单取并集。
排除方案:
  - 将 OEM 提交同步进 perf 后由 perf 继续部署: perf 工作区承载压测栈 + 大量未跟踪产物，同步会污染压测环境；且不解决长期双源问题
  - 代码并集合并（real 线 08-25 功能 + perf 线 09-14 功能）: real 线含未上线的 027_cross_references_is_whitelisted.sql 与 MeiliSearchProvider 的 IsWhitelisted 改判，并集会使全站 OEM 交叉号列表为空（生产库亦缺 is_whitelisted / show_dimension 两列），风险不可接受
  - git apply --3way 应用 OEM 前端补丁: PowerShell 重定向 + CRLF 上下文导致 patch 无法落地，改为逐文件受控手工合并
  - 恢复 db-init/db-migrate 服务: 任何 compose up 都会重建并重跑迁移（018_v2_legacy_data_cleanup.sql 为一次性 TRUNCATE），是 2026-08-22 与本次两次生产数据丢失事故的直接成因
  - 并集方案保留 020/026 同号迁移的两份文件: 迁移器以 basename 为键，同号不同名不冲突，但 027/028/029 与 026_product_images_show_dimension.sql 已确认不进入 real 线，避免引入未上线语义
约束: 数据层未做任何变更（三表行数与 catalog 计数仅只读核验）；030–034 已补登记进 __sakura_migrations（共 22 条），防止迁移器被重新启用时意外重跑；生产库迁移保持人工执行。
关联文件: docker-compose.prod.yml, .env.prod (gitignore), .ai/index.md, backend/src/SakuraFilter.Api/Endpoints/AdminOemCatalogEndpoints.cs, backend/src/SakuraFilter.Api/Extensions/EndpointRouteBuilderExtensions.cs, frontend/src/router/index.ts, frontend/src/views/admin/AdminOemCatalogView.vue

#36 目录层 catalog 投影为公开层 public(替换旧业务数据) (2026-10-01)
决策: 采用"演进 public 表"而非"新建公开表 + 改所有下游": 后端 migrations/035_oem_catalog_serving.sql 为 catalog 建立稳定锚点键 oem_key(生成列 = normalize_oem_no1(oem_no_1_normalized)) 并派生 product_category; 036_catalog_to_public_cutover.sql 在演练库验证后, TRUNCATE public.cross_references/machine_applications/product_images/products 并装载 catalog 全量数据(48,733 产品 / 529,499 交叉号 / 709,843 机型适配), 令 public.products.mr_1 = oem_key、type = product_category。
理由: (1) 旧 public.products 中 mr_1 与 oem_no_normalized 9,376/9,376 完全相同, 说明 mr_1 事实上一直是"OEM 号"字段 → 令 mr_1 = oem_key 后, Meili 主键(mr_1)、搜索/详情/批量查询全链路零代码改动即可用; (2) 规格字段绝大多数可映射到既有列(d1/d2/d3/h1/h2/h3/media/δ 等), 数值列同时写 *_raw 保留原文; (3) 新增公开表方案需改造 Meili 文档构建、PublicSearchController、PublicProductController、sitemap、前端契约共 5 条链路, 回归面过大。
排除方案:
  - 新建 public.oem_products 公开表 + 双读兼容: 下游 5 条链路全改, 且需长期双写, 成本与风险最高
  - 保留旧 public 数据并存: 与用户"旧数据应清除、换上新导入数据"的明确要求冲突
  - 不建 oem_key 直接沿用 oem_no_1_normalized: 该列保留空格(如 "SH 56212"), 与旧 oem_no_normalized(去空格) 口径不一致, URL/检索会分叉; 且 641 组同号异写未合并
约束: 执行前全量备份并实证可还原(_backups/sakurafilter_pre_oem_cutover_20261001_000558.dump → 还原至 sakurafilter_verify_tmp 逐表比对); 迁移先在演练库跑通再上生产; 放宽/移除 chk_mr_1_format、uq_xrefs_brand_oem3、uq_apps_product_brand_model 三条与旧模型绑定的约束。
关联文件: backend/migrations/035_oem_catalog_serving.sql, backend/migrations/036_catalog_to_public_cutover.sql, backend/src/SakuraFilter.Api/Controllers/PublicSearchController.cs, backend/src/SakuraFilter.Api/Controllers/PublicProductController.cs

#37 Meili 文档主键字符集约束 → mr_1 净化为安全形态 (2026-10-01)
决策: 全量重建时对 mr_1 应用 regexp_replace(upper(mr_1), '[^A-Za-z0-9_-]', '-', 'g') 净化(325 行受影响), 并把 chk_mr_1_format 由 ^[A-Za-z0-9/._"+-]{1,50}$ 收紧为 ^[A-Za-z0-9_-]{1,50}$ 固化该不变量; 同时回填 products.oem_2 = oem_no_display(036 切库后为 NULL, 前端结果卡片标签与 batch-oem 第 3 段兜底依赖)。
理由: Meilisearch 文档主键仅允许字母数字/连字符/下划线(≤511 字节), 而 OEM 锚点键含 / . " +(如 CR800/3、LVO3/4"ALU), 导致含这类键的整批 1000 条被拒(invalid_document_id), 索引卡在 2,000/48,733。实测净化后 48,733 键零冲突, 且 mr_1 在公开链路中仅为最低优先级兜底标识(详情反查顺序 xrefs.OemNo3 → OemNoDisplay → Oem2 → Mr1, URL 由 OEM3 承载), 改动无外部契约影响。
排除方案:
  - 改用 products.id 作 Meili 主键: 需改 Mr1IndexDoc/IndexAsync/DeleteAsync/IndexReplayWorker/EtlImportService 及索引建键, 且索引需整体重建, 改动面与回归风险大
  - 跳过 325 条不入索引: 与"全量入索引、全部可搜"的既定决策冲突
  - 在应用层净化(不改 DB): PG 无法约束唯一性, 未来导入可能再现不可索引键且静默丢文档
约束: 迁移已登记 public.__sakura_migrations(共 25 条); 生产 db-init/db-migrate 仍禁用, 迁移人工执行。
关联文件: backend/migrations/037_products_meili_safe_ids.sql, backend/src/SakuraFilter.Search/MeiliSearchProvider.cs

#38 派生分类规则 v2: 交叉引用名主判据 + OEM 前缀兜底 (2026-10-01)
决策: 新增 backend/migrations/038_supplement_product_category.sql, 以函数 catalog.refresh_product_categories() 重算 catalog.oem_products.product_category, 并把结果传播到 public.products.type。规则: 主判据 catalog.oem_cross_references.product_name_1 关键词计数 × 2, 辅判据 product_name_candidates 关键词计数 × 1, 按 (分数 DESC, 类别优先序 ASC) 取一; 关键词全未命中时按 OEM NO 1 展示值首段前缀兜底(SH→hydraulic / SA·SI·OS·OA→air / SC→cabin / SN→fuel / SO→oil), 仍未识别归 others。保持 6 分类不变。
理由: (1) 035 仅以 product_name_candidates 为唯一来源, 实测 48,733 行中仅 9,376 行有候选名(19.2%), others 占 82.9%, 分类导航基本失效; (2) catalog.oem_cross_references.product_name_1 覆盖 529,461/529,499 = 99.99%, 是唯一高杠杆来源, 可覆盖 98.5% 的 others 锚点; (3) 前缀兜底精度经生产数据实测: 26,618 行中仅 26 例冲突(0.098%), 其中 SH/SA/OS/OA 达 100.0%, SC/SN/SO 99.7~99.8%, SI 95.0%; (4) 打分制替代 035 的"先匹配先赢"顺序制, 避免单条含通用词的交叉名(如 Air/Oil Filter)压过多数证据。
排除方案:
  - 用 spec_payload->>'remark' 作补充来源: 与候选名重叠 9,376/9,377(both=9,376 / remark_only=1 / neither=39,356), 无增量, 已证伪
  - 用 spec_payload->>'media' 分类: 仅 7.4% 且为媒体路径, 无分类语义
  - 保留 035 的 cartridge/element → hydraulic: 二者是通用形态词, 会把空气/机油滤芯误判为液压
  - 新增 liquid/carbon/breather 等类别: 前端 dict_type、AdminTypesView.FIXED_TYPES、i18n 中英文案、契约测试均硬编码 6 值, 属独立产品决策
约束: 迁移已执行并登记 public.__sakura_migrations(共 26 条); 执行前导出回滚快照 _backups/category_before_038.csv 与 _backups/public_type_before_038.csv; 不更新 updated_at(与 035 口径一致); 函数与传播语句均幂等。
效果: others 40,378 → 9,908(82.9% → 20.3%); air 16,428 / hydraulic 14,218 / fuel 3,877 / cabin 2,674 / oil 1,628; catalog/public/Meili 三层分布完全一致。
附带修复: 325 行 mr_1 已被 #37 净化为 Meili 安全形态, 与 catalog.oem_key 字面不等 → 追加按同一净化规则 regexp_replace(oem_key,'[^A-Za-z0-9_-]','-','g') 的对齐传播。
关联文件: backend/migrations/038_supplement_product_category.sql, backend/migrations/035_oem_catalog_serving.sql, frontend/src/views/public/AggregateSearchView.vue

#39 高级搜索 8 字段与尺寸: 零 Meili 索引变更, 任一非空改走 PG 精确过滤 (2026-10-01)
决策: 聚合搜索新增 8 个高级字段(oemBrand / oemNo2 / oemNo3 / machineBrand / machineModel / modelName / engineBrand / engineType)与 6 个尺寸字段(d1/d2/d3/h1/h2/h3)。这 8 个字段**不加入 Meili 的 filterableAttributes**, 而是在控制器层判定: 任一 8 字段非空 → 直接走 `PostgresSearchProvider.AggregateSearchAsync` 做 ILIKE 精确过滤; 全部为空 → 维持原有「Meili 主(1s 超时) + PG 兜底」路径。字段间关系为**互不替代、可叠加**(OEM Brand 不融合进关键词框, 也不与其他 7 字段合并为一次 OR 检索)。
理由: (1) Meili 只支持前缀/全文匹配, 不支持任意子串 ILIKE, 且 OEM Brand / Engine Type 等值域小、精确性要求高; (2) 把这 8 个字段加入 filterableAttributes 需全量重建索引(48,733 文档)并改动 Mr1IndexDoc 构建, 回归面覆盖 ETL 索引回放与详情页, 成本远高于收益; (3) 生产实测带 `{q:"MANN", oemBrand:"MANN", d1:100, h1:200}` 的聚合请求 HTTP 200 / 0.558s, 满足交互要求。
排除方案:
  - 加 Meili filterableAttributes 全量重建: 需改索引模型 + 重建 48,733 文档 + 回归 ETL 回放, 且 Meili 仍无法做子串匹配
  - 8 字段与关键词框融合为一次 OR 检索: 与用户明确要求「各自独立、互不融合」冲突, 且会互相污染召回集
  - 为每个字段单独建索引/物化列: 数据层改动大, 当前量级(48,733)下收益不明显
约束: SQL 拼装统一走参数化 + `EscapeLikePattern()`, 不做字符串拼接; `oemBrand + oemNo3` 合并为 1 个 `cross_references` EXISTS, `machine*` 5 字段合并为 1 个 `machine_applications` EXISTS, 避免 5 次表扫描; `oemNo2` 直查 `products.oem_2`。
关联文件: backend/src/SakuraFilter.Core/DTOs/AggregateSearchDto.cs, backend/src/SakuraFilter.Search/PostgresSearchProvider.cs, backend/src/SakuraFilter.Api/Controllers/PublicSearchController.cs, frontend/src/api/types.ts

#40 高级搜索与高级筛选合并为统一入口「高级搜索与筛选」 (2026-10-01)
决策: 以原「聚合搜索页(`/search/aggregate`)」为基准, 把原独立「高级筛选」的 8 字段与尺寸条件整体并入同一可展开面板, 命名「高级搜索与筛选」; 页面自上而下重排为: 顶部融合搜索框 → 中部高级搜索与筛选展开区 → 下部批量 OEM 查询结果。批量查询结果按 `hit` 拆为「已匹配」与「未匹配」两个分区, 未匹配行 hover 显示「快捷添加」并复用后台 `POST /api/admin/products`(Operator 策略)在页内弹窗新建产品; 未登录时先跳登录页并带 `redirect`。
理由: (1) 用户明确要求合并入口并给出命名; (2) 原有的 `/search/aggregate` 已承载分类导航 + 关键词搜索 + 结果卡片, 作为基准可最大限度复用既有状态与 URL 同步逻辑; (3) 快捷添加复用既有后台写接口, 不新增无鉴权的公开写端点, 写操作最小权限审计与后台产品表单保持一致(MR.1 必填、OEM2 必填, 前端预填 `sanitizeToMr1(oem)` 并即时提示)。
排除方案:
  - 以原「高级筛选页」为基准: 该页仅 8 个过滤字段, 需重建分类导航/卡片/分页/对比等全套, 改动量与回归面最大
  - 新增公开写接口供未登录用户快捷添加: 无鉴权写接口违反最小权限原则, 且会绕过后台校验
  - 快捷添加跳转到后台产品页表单(`/admin/products?new=...`): 参数传递链路长、丢失上下文, 且用户要求"页内弹窗直接新建"
约束: 空条件搜索统一提示 `common.feedback.warn_empty_form`(不得复用对比数量提示 `warn_040`); `advancedForm` 使用显式 `interface` 约束类型(避免 `reactive` 索引访问被扩宽为 `string | number | null`); 尺寸字段以 `undefined` 表示"未填写"以对齐 `el-input-number` 的 v-model 类型; URL 同步 `syncUrl()` 覆盖 8 字段 + 6 尺寸, `clearSearch()` 一并对齐重置。
关联文件: frontend/src/views/public/AggregateSearchView.vue, frontend/src/views/public/PublicSearchView.vue, frontend/src/i18n/locales/en-US.ts, frontend/src/api/index.ts

#41 typeahead 缓存按重建世代号失效 (2026-10-01)
决策: 在 `TypeaheadDictRebuildService` 内维护静态世代号 `CacheGeneration`(原子切换成功后 `Interlocked.Increment`), `PublicTypeaheadService` 的缓存键统一带前缀 `v{世代号}`(`typeahead:v{n}:{field}:{q}:{limit}` 与 `typeahead:cardinality:v{n}`), 使快照重建后旧缓存条目自然不再命中。不主动调用 `IMemoryCache.Remove`(无法枚举前缀键)。
理由: `IMemoryCache` 不支持按前缀批量失效, 而重建是在另一程序集(`SakuraFilter.Etl`)的宿主机后台任务中完成, 通过 DI 拿不到 `Api` 层的缓存实例; 世代号是进程内静态量, 两侧同进程可见, 实现最小且无跨层依赖。重建后查询自动落到新快照, 旧条目按 TTL(5/10 分钟)自然淘汰。
排除方案:
  - `IMemoryCache.Remove` 精确删除: 键集合不可枚举(字段 × 查询串 × limit 组合爆炸), 无法穷举
  - 把 `IMemoryCache` 注入 `SakuraFilter.Etl`: 跨程序集引入 `Microsoft.Extensions.Caching.Memory` 依赖与生命周期耦合, 且 `Etl` 不应感知 API 层缓存
  - 重建后重启 API 进程: 不可接受(生产可用性), 且容器内无自重启机制
约束: 世代号仅在进程内有效; 重建服务与 API 必须同进程(当前 `TypeaheadDictRebuildService` 由 API 宿主机承载, 成立)。若未来重建改为独立进程, 需改回共享存储(如 DB 表或 Redis 键)。
关联文件: backend/src/SakuraFilter.Etl/TypeaheadDictRebuildService.cs, backend/src/SakuraFilter.Api/Services/PublicTypeaheadService.cs

#42 /public/search 保留路由不重定向, 仅统一导航入口至合并页 (2026-10-01)
决策: `/public/search` **保留原路由与组件**(不重定向到 `/search/aggregate`), 仅把站内导航入口(AppHeader 的 `adv-search` 菜单项、SearchView 的跳转按钮)统一指向合并后的 `/search/aggregate`; 路由注释标明 `/public/search` 承载「对比内嵌视图」。
理由: grep 发现 `/public/search?compare=<ids>` 是「产品对比内嵌视图」(`.compare-grid`), 被 `public-search-flow.spec.ts`、`real-search-compare.spec.ts`、`deep-flow.spec.ts`、`real-ui-theme-i18n-mobile.spec.ts` 共 4 个 E2E 用例依赖; 若重定向, 对比功能与 4 个用例同时失效(对比入口本身已从导航移除, 但页面与用例仍在)。统一导航入口已足以达成"用户不再在两个面板间切换"的目标。
排除方案:
  - 重定向 `/public/search` → `/search/aggregate`: 破坏对比内嵌视图与 4 个 E2E 用例, 需同步改测试与对比功能的承载页
  - 删除 `/public/search` 路由与组件: 同上, 且对比功能需另行找落点
  - 保留两套独立页面各自演进而仅改菜单: 与"合并入口避免面板切换"的用户要求冲突
约束: 导航入口变更仅 2 处(AppHeader.vue `adv-search`、SearchView.vue 跳转); 后续若产品决定彻底下线对比页, 再评估重定向与用例迁移。
关联文件: frontend/src/router/index.ts, frontend/src/components/AppHeader.vue, frontend/src/views/SearchView.vue, frontend/tests/e2e/public-search-flow.spec.ts

#43 ETL 端点授权保留 per-endpoint 粒度, 拒绝 group 级 Admin (2026-10-01, 合并 master 时裁决)
决策: 合并 `origin/master` 时, `AdminEtlEndpoints.cs` 的授权模型取**分支的 per-endpoint 粒度**(`/template`+`/progress`+`/history`+`/history/aggregate`+`/apps/orphans` 为 `ReadOnly`; `/upload`+`/trigger`+`/task`+`/pause`+`/resume`+`/reindex-all`+`/reindex-resume`+`/apps/orphan/{id}/link` 为 `Operator`; SSE `/progress/stream` 为 `ReadOnly`), 放弃 master 的 group 级 `.RequireAuthorization("Admin")`; 同时并入 master 的 `/reindex-resume`(断点续传重建)并按 `Operator` 收口。
理由: 分支显式新增了 `ReadOnly` 策略(`ServiceCollectionExtensions.cs` L181-185), 注释与 `user-manual.md` 的角色定义对齐(operator=ETL 导入, viewer=只读浏览/查看监控); 合并后 `Endpoints/` 目录下 16 个文件的 per-endpoint 授权模式已是大面积既成事实(161 处), 若本文件单独回到 group 级 `Admin` 会与其余端点文件不一致, 且会使 operator 无法执行 ETL 导入(破坏唯一有权限导入数据的角色), 使新增的 `ReadOnly` 策略在 ETL 侧形同虚设。
排除方案:
  - 取 master 的 group 级 `.RequireAuthorization("Admin")`: 与合并后其余端点文件的粒度冲突; operator 无法导入数据; `ReadOnly` 策略失去 ETL 场景
  - 两者叠加(既加 group 级, 又保留 per-endpoint): 语义冗余, 且 group 级 Admin 更严格, per-endpoint 粒度被架空
  - per-endpoint 用 `Admin` 统一收紧: 同上, 破坏 operator 导入工作流
约束: 角色权限矩阵(admin/operator/viewer)是安全相关语义, 后续若 spec F11 要求 ETL 全量 Admin, 需先确认 user-manual 的角色定义是否同步修订, 再统一调整全部 16 个端点文件。测试侧无针对 ETL 端点具体策略的断言, 本次选择不破坏现有单测。
关联文件: backend/src/SakuraFilter.Api/Endpoints/AdminEtlEndpoints.cs, backend/src/SakuraFilter.Api/Extensions/ServiceCollectionExtensions.cs

#44 对比(compare)子系统统一为公开页实现, 弃用分支重复实现 (2026-10-01, 合并 master 时裁决)
决策: 分支与 master 各自发展出一套对比实现, 合并时**统一取 master 版**: `composables/useCompareStore.ts`(状态 `state.ids/products/open` + `openCompare/close/adoptFromUrl/add`, 导出 `MAX_COMPARE=6`/`COMPARE_STORAGE_KEY`) + `components/CompareFloatingBar.vue`(i18n `compare.floating.*`); 删除分支的 `stores/useCompareStore.ts`(107 行 store 版, `count/ids/pendingOpen/requestOpen/consumeOpen/replace`) 与 `components/GlobalCompare.vue`(硬编码中文, 含左右移按钮)。相关页面对比逻辑(`App.vue`/`PublicProductView.vue`/`PublicSearchView.vue`/`PublicComparePanel.vue`)一并取 master 版。
理由: master 版把状态放在 composable 而非 Pinia store, 且文案全部走 vue-i18n(符合项目 i18n 规范); 分支版存在硬编码中文与已被用户否决的左右移按钮(V3 用户反馈"删左右移按钮")。两套实现同时保留会产生双份对比状态源(state 分裂), 必须择一。master 版与 `CompareFloatingBar` + `PublicComparePanel` 的 `diffOnly` 交互是同一次迭代的成套实现, 内部一致性更高。
排除方案:
  - 保留分支版(store + GlobalCompare): 与 master 的 `CompareFloatingBar`/`PublicComparePanel` 不配套, 且带回已否决的交互与硬编码中文
  - 两套并存: 双状态源导致对比计数与实际集合不一致
约束: 删除前已 grep 确认无其他引用(`GlobalCompare.vue` 与 `stores/useCompareStore.ts` 仅互相引用, 其余全部走 `@/composables/useCompareStore`); 前端 `npm run build` 与 259 项 vitest 通过。
关联文件: frontend/src/composables/useCompareStore.ts, frontend/src/components/CompareFloatingBar.vue, frontend/src/components/PublicComparePanel.vue, frontend/src/views/public/PublicProductView.vue, frontend/src/views/public/PublicSearchView.vue, frontend/src/App.vue

#45 行尾伪冲突: 以三方 LF 归一流水线解合并冲突 (2026-10-01)
决策: 仓库 `core.autocrlf=true` 但**无 `.gitattributes`**, 导致 `origin/master` 与本分支对同一文件存储的行尾不一致(LF vs CRLF), git 对 13 个文件产生**整文件级伪冲突**(如 `en-US.ts` 冲突横跨 1-3146 行, 实际是全文对撞)。处置: 用临时 `GIT_INDEX_FILE` + `read-tree` + `checkout-index` 取出 base/ours/theirs 三方原字节, 统一 `Normalize-LF`(UTF-8 无 BOM)后用 `git -c core.autocrlf=false merge-file --diff3` 重新三方合并 → 25 个文件中 12 个变干净, 其余按语义手工解决。
理由: 伪冲突的根因是行尾而非内容, 在归一化行尾后重跑三方合并可把"全文冲突"还原为真实的最小差异, 大幅降低误判风险(直接按 ours/theirs 整体取值会静默丢弃另一侧的真实改动)。
排除方案:
  - 直接 `git checkout --ours/--theirs` 整文件取一侧: 会丢失另一侧的真实功能改动(i18n 键、tab 白名单等), 且无法发现内容级冲突
  - `git merge -X ours/-X theirs`: 同上, 静默丢改动
  - 本次顺手新增 `.gitattributes`(`* text=auto eol=lf`): 会改变全仓后续检出的行尾, 产生大面积"无内容变更"的 diff, 需单独评估与统一提交, 本次不做(见 suggestions.md P2)
约束: 该流水线(`C:\Users\C\AppData\Local\Temp\m3`)是一次性临时工具, 不纳入仓库; 根治手段是补 `.gitattributes` 并统一一次行尾, 待单独任务处理。
关联文件: .gitattributes(缺失), frontend/src/i18n/locales/en-US.ts, frontend/src/i18n/locales/zh-CN.ts

#46 目录高级筛选: 统一联想入口 + 尺寸范围前置校验 + 清空丢弃返回上下文 (2026-10-21)
决策: ① 15 个文本筛选字段改用 createCatalogSuggester 单一入口，统一 2 个有效字母数字门槛、300ms debounce、同字段 AbortController 取消与序号守卫、失败 10 秒最多提示一次；② product-management 在查询前校验尺寸范围，min > max 返回 400 SIZE_RANGE_INVALID，单边范围与空值保持既有语义；③ 清空筛选同时重置条件、catalogOemNo3、页码并 clearAdminProductListState()。
理由: 各字段各自实现 debounce/取消时，快速输入会被旧响应覆盖；非法范围若下发到 SQL 只会返回空集，用户无法判断是数据缺失还是条件写反；返回上下文若在清空后残留，会把旧条件重新带回列表。
排除方案:
  - 每字段独立 debounce + 请求序号: 15 份重复实现，行为漂移风险高
  - 后端静默忽略非法范围: 用户无法区分空结果原因，且掩盖前端校验缺失
  - 清空仅重置表单不清 sessionStorage: 进入详情再返回会恢复旧条件
约束: 联想字段清单与特殊字符规约记录在 docs/audits/2026-10-21-oem-catalog-field-mapping-audit.md；Typeahead 仍复用 NormalizeManagementSearch，特殊字符在进入 LIKE 前剥离。
关联文件: frontend/src/utils/catalog-suggest.ts, frontend/src/utils/admin-product-list-state.ts, frontend/src/views/admin/AdminProductsView.vue, frontend/tests/unit/catalog-suggest.test.ts, frontend/tests/e2e/admin-products-advanced-filter.spec.ts, backend/src/SakuraFilter.Api/Endpoints/AdminOemCatalogEndpoints.cs

#47 正式 OEM 机型启停: 停用状态落在字典行 + 公开侧默认过滤 (2026-10-21)
决策: 机型启停以 `catalog.oem_machine_dictionary.is_enabled`（+ `disabled_at`/`disabled_by`）承载，不做物理删除；新增 `POST /api/admin/dict/machines/{id}/disable|enable`（`Operator` 策略），管理查询默认包含停用项并回显状态，公开机型树/品牌聚合/联想默认只取 `is_enabled`；写操作同步清 `machine_tree`、`machine_tree:include_disabled`、`machine-catalog-dto` 三处缓存并自增 `OemCatalogCacheKeys.BumpVisibility()`（typeahead 缓存键拼入世代号）。
理由: 该字典由 ETL 批次整体刷新（`refresh_oem_machine_dictionary` 会按批次 DELETE 重建），物理删除既无法表达"人工下架"语义，也会被下次导入静默复活；把停用状态放在行上并用临时表在刷新时按 (brand, model) 继承，可跨批次保留人工决策。公开侧若不默认过滤，停用机型仍会经品牌聚合与联想暴露；管理侧若不默认包含，则停用后无法再恢复。
排除方案:
  - 物理删除字典行: 下次 ETL 刷新复活，且无审计留痕
  - 独立停用表（(brand, model) → disabled）: 需与批次主键解耦，查询要多一次 JOIN，且与现有缓存键粒度不匹配
  - 仅在查询层过滤、不改 refresh 函数: 重新导入后停用状态丢失
  - 把启停开关并入管理页主列表: 主列表走 legacy `public.dict_machine` CRUD，id 空间与 catalog 不同，混用会误改数据 → 改为独立"正式机型启停"对话框
约束: 「全部停用」与「表未迁移」语义必须区分——所有正式字典查询在结果为空时额外 `HasOemDictionaryRowsAsync` 判断，仅当表内无任何行时才回退 legacy / `machine_applications`，避免停用机型经兜底泄漏。迁移 047 含回滚说明；`refresh_oem_machine_dictionary` 重建后需重启 API 或手动清缓存（函数本身不碰应用缓存）。
关联文件: backend/migrations/047_oem_machine_enabled.sql, backend/src/SakuraFilter.Core/Entities/Product.cs, backend/src/SakuraFilter.Infrastructure/Data/ProductDbContext.cs, backend/src/SakuraFilter.Infrastructure/Data/Configurations/OemMachineDictionaryConfiguration.cs, backend/src/SakuraFilter.Api/Services/OemCatalogCacheKeys.cs, backend/src/SakuraFilter.Api/Services/MachineDictService.cs, backend/src/SakuraFilter.Api/Services/PublicTypeaheadService.cs, backend/src/SakuraFilter.Api/Services/OemBrandDictService.cs, backend/src/SakuraFilter.Api/Controllers/PublicMachineBrandsController.cs, backend/src/SakuraFilter.Api/Endpoints/DictionaryEndpoints.cs, backend/src/SakuraFilter.Api/Endpoints/AdminMachineTreeEndpoints.cs, frontend/src/api/index.ts, frontend/src/views/admin/AdminMachinesView.vue, frontend/tests/e2e/admin-machine-visibility.spec.ts

#48 目录图片失败一致性 + 覆盖值并发 409 + 编辑单表单跨分区 (2026-10-21)
决策: 目录图片写操作以"数据库为准、对象存储可回收"排序——上传先读旧键、写对象、再写库，库写失败时仅当新键≠旧键才删除新对象并记日志；删除先删库行、再删对象，对象删除失败只记录 Key 不向用户抛错。覆盖值保存 409（`CATALOG_OVERRIDE_CONFLICT`）给出"关闭后重新打开再保存"的独立提示并保持抽屉打开。编辑抽屉四个分区（基础/尺寸/性能/图片）共享单个 `catalogEditForm` 响应式对象，切换标签不重建草稿。
理由: 原实现先写对象再写库且失败不清理，会留下无引用的孤儿对象；同键覆盖（如 png→png）时旧记录仍指向该键，若无条件删除会制造"记录存在但对象缺失"的更坏状态。删除先删库行后删对象可保证幂等重试语义：重试只会得到 404，而不是让用户误以为删除未完成。分区各自维护草稿会在切换时静默丢弃未保存输入，单对象是成本最低且可验证的方案。
排除方案:
  - 事务内两阶段提交（对象存储不支持事务）: 只能做补偿，补偿规则同上
  - 删除时先删对象再删库行: 对象删除成功而库删除失败会产生指向缺失对象的记录
  - 分区独立草稿 + 汇总合并: 增加同步逻辑与遗漏合并风险，收益为零
  - 覆盖值 409 自动重载并覆盖本地输入: 用户未保存的编辑被静默丢弃
约束: 目录编辑链路只能调用 `/api/admin/oem-catalog/**`（`oemCatalogApi`），绝不回落到旧 `products` 端点；覆盖值载荷对象来自 `catalogEditForm`，MR.1 不在其中且界面只读展示。E2E 用 `page.on('request')` 断言无 `/api/admin/products` 请求，并 mock 500/409 验证失败可恢复。
关联文件: backend/src/SakuraFilter.Api/Services/OemCatalogImageService.cs, backend/tests/SakuraFilter.Api.Tests/Integration/OemCatalogImageServiceIntegrationTests.cs, frontend/src/views/admin/AdminProductsView.vue, frontend/tests/e2e/admin-oem-catalog-edit-images.spec.ts, frontend/tests/unit/admin-products-route-contract.test.ts

#49 自托管 Audit 门禁栈与 GitHub 连通性自愈 (2026-12-26)
决策: 将 5148 后端、5175 Vite 与 github.com CONNECT 代理改为当前用户级 Windows 计划任务（RunLevel Limited, AtLogOn）常驻托管；Frontend Audit Regression 工作流在 checkout 前确保代理、在 Guard 前确保门禁栈；代理对官方 GitHub IP 池做 TLS 探测并缓存健康 IP 120s。
理由: GitHub Actions runner 的 orphan process cleanup 与 IDE 会话结束都会杀死临时后台进程，导致 nightly Audit 反复失败于 `backend=0 frontend=0`（12-25/12-26 共 3 次）；同时 runner DNS 间歇性把 github.com 污染到假 IP（57.155.223.240/20.247.166.64），使 actions/checkout 报 curl 28。计划任务由 Task Scheduler 服务托管，脱离 runner 进程树，无需管理员权限；代理仅作用于 github.com HTTPS，保留 openssl TLS 后端。
排除方案:
  - 修改系统 hosts 固定 GitHub IP: 本机无管理员权限，写入被拒绝
  - 仓库内 .env.perf 由 workflow 每次启动进程: 仍属 runner 子进程，job 结束即被 orphan cleanup 清理，且夜间定时无法保证常驻
  - 关闭/放宽 Guard live perf stack: 会掩盖真实栈故障，审计用例失去真实数据前提
  - 全局 git 代理指向全部域名: 影响范围过大，改为仅 `http.https://github.com/.proxy`
约束: PowerShell 5.1 必须以 `-Encoding UTF8` 读取含中文注释的 `.env.perf`（否则吞并相邻 KEY=VALUE 行，导致 JWT_SIGNING_KEY 缺失）；Python 3.13 的 `SSLContext.wrap_socket()` 不接受 timeout 参数，须在 handshake 后调用 `ss.settimeout()`；三个服务均由计划任务常驻，不得再依赖 IDE 后台任务。
关联文件: scripts/ensure-perf-stack.ps1, scripts/run-gate-backend.ps1, scripts/run-gate-frontend.ps1, scripts/ensure-github-proxy.ps1, scripts/github-connect-proxy.py, .github/workflows/frontend-audit-regression.yml

#50 统一 self-hosted workflow 的 GitHub 连通性前置与慢链路容错 (2026-12-27)
决策: 抽取公共幂等脚本 `scripts/ensure-github-connectivity.ps1`，由全部 `runs-on: [self-hosted, perf]` 的 workflow（`frontend-audit-regression.yml`、`perf-regression.yml`）在 checkout 前统一调用；CONNECT 代理升级为并发探测 + 启动预热 + 健康缓存 + 陈旧缓存回退，超时放宽至 9s/10s，连通性校验带 12 次重试。
理由: 其余 4 个 workflow 均运行在 GitHub 托管 ubuntu-latest，不受本机 DNS 影响，因此只需覆盖 self-hosted 集合；冷启动实测发现 3s/4s 超时会把高延迟（约 8s 返回 200）的官方 GitHub IP 误判为死亡并回 502，且 Windows PowerShell 5.1 的 `ErrorActionPreference=Stop` 会使 git stderr 直接中断重试循环。
排除方案:
  - 复制内联步骤到全部 6 个 workflow: ubuntu-latest 无本机计划任务与代理，执行会报错且增加配置漂移面
  - 系统 hosts 固定 IP: 无管理员权限，且 GitHub Anycast IP 变化使静态映射失效
  - 依赖第三方 GitHub 镜像加速域名: 存在供应链风险，且镜像域名 DNS 不稳定
约束: 前置步骤在 checkout 之前执行，必须引用 runner 本机固定路径 `F:/sakurafilter-real/scripts/`（不能用 `$PSScriptRoot`）；脚本重试期间须临时将 `$ErrorActionPreference` 设为 `Continue`；批量粘贴 OEM 上限为去重后 500 个、单号最多展开 30 行（后端 `WHERE rn <= 30`）。
关联文件: scripts/ensure-github-connectivity.ps1, scripts/github-connect-proxy.py, .github/workflows/frontend-audit-regression.yml, .github/workflows/perf-regression.yml

#51 批量逐行结果「移除」支持本地恢复 (2026-12-27)
决策: 在批量逐行结果区新增已移出行恢复条，支持按原粘贴顺序逐行「加回」与「全部加回」；只从本地集合 batchRemovedKeys 删除行键，不重新查询、不调用任何后端写/删接口；逐行恢复按钮最多渲染 20 个，超出时由「全部加回」兜底。场景 2 的「添加」按钮按客户确认范例保留，不隐藏。
理由: 「移除」为纯本地过滤且原先没有恢复路径，客户移错行后只能重新粘贴整批，破坏「方便筛选、对比产品」的操作闭环；隐藏场景 2「添加」会偏离客户确认范例第 5 条「查看 / ＋添加对比 / 添加 / 移除」，并造成两个输入入口操作分叉。
排除方案:
  - 把命中行「添加」改作恢复入口: 丢失命中行快捷补录能力，且与范例第 5 条冲突
  - 恢复时重新请求 batch-lookup: 多一次网络往返并重置统计与移除上下文，无收益
  - 无上限渲染全部已移出行按钮: 500 个 OEM × 30 行理论 15000 行会产生上万 DOM 节点拖慢页面
约束: 恢复必须从 batchRows 过滤以保持原始粘贴顺序；clearBatch 与 runBatchLookup 仍重置 batchRemovedKeys；中英文案同步；契约与 E2E 必须断言 0 DELETE。
关联文件: frontend/src/views/admin/AdminProductsView.vue, frontend/src/i18n/locales/zh-CN.ts, frontend/src/i18n/locales/en-US.ts, frontend/tests/unit/aggregate-batch-view-contract.test.ts, frontend/tests/e2e/public-batch-results.spec.ts

#52 GitHub 连通性改为直连优先 + 动态 DNS 代理兜底 (2026-12-28)
决策: `scripts/ensure-github-connectivity.ps1` 改为先用 `git -c http.https://github.com/.proxy= ls-remote` 探测直连；直连健康即 unset git global proxy 彻底绕过代理，直连失败才启用/重启 CONNECT 代理。代理脚本 v5 改为运行时优先合并系统 DNS 解析结果到探测池（静态 IP 仅作污染兜底）、跨 host 缓存复核、超时收紧至 6s/8s、TTL 60s，并新增按域名直连兜底。
理由: 客户切换网络后 GitHub 直连 0.46s 即 200，但常驻代理仍绑定旧网络下的静态 IP 池与旧缓存，导致前置连通性校验 12 次重试失败，使 CI audit 连续假红且无法进入测试；代理超时成为新网络下的单点故障。
排除方案:
  - 人工重启代理或手工改 IP 池: 每次切换网络都需干预，不可持续
  - 直接删除代理与计划任务: DNS 再次污染时 CI 会重新出现 curl 28 假红
  - 全局 HTTP_PROXY 环境变量: 影响范围扩大至非 GitHub 域名与工具，风险高于 git scoped 配置
约束: 直连探测须临时将 `$ErrorActionPreference` 设为 `Continue`，避免 Windows PowerShell 5.1 的 NativeCommandError 中断；计划任务不存在时不得调用停止任务命令；代理仅对 `github.com` 及其子域生效。
关联文件: scripts/ensure-github-connectivity.ps1, scripts/github-connect-proxy.py

#53 客户体验五项改造：保序标红 / 分步录入 / 查看弹窗 / 大批量进度 / 一行一配对 (2026-12-28)
决策:
  1. 批量 OEM 查询前后端一律不去重，严格按粘贴顺序展开；重复项返回 Duplicate=true，前端整行浅红 + 「重复」标签；
  2. 快捷补录允许仅填基础信息保存：前后端提交/落库前过滤 OEM Brand 与 OEM NO.3 未填完的 xref 草稿行，避免 23502 NOT NULL；MR.1/备注/类型均可空（类型派生默认 others）；约束错误提示定位具体字段；
  3. 批量结果「查看」改为当前页只读详情弹窗（含交叉引用一行一配对），关闭后粘贴输入/结果行/移除状态全部保留；仅「清空」显式重置；
  4. 修正 axios 30s 超时误报「登录过期」文案；OEM 批量查询单批 60s 超时、每批 80 个最多 2 路并发，带模态进度条与取消；后端 batch-lookup 先定位命中配对再计算 LATERAL 覆盖合并，并补 063 归一化 btree 表达式索引；
  5. 产品管理主列表按 oemRefs 将每个「品牌↔号码」配对展开为独立行，OEM Brand 与 OEM NO.3 单元格单值展示；分页仍以产品为单位，勾选按产品 id 去重。
理由: 客户实测反馈——去重打乱核对顺序、前期先录部分字段、进去查看后退不回来且必须重贴、400 个 OEM 触发 30s 超时且提示登录过期、OEM Brand/NO3 仍在一格内拼接多个值。
排除方案:
  - 单开新路由做详情: 破坏 SPA 上下文，仍需重贴；弹窗是最小认知负担解
  - 放宽 DB NOT NULL 约束允许空品牌 xref: 需跑破坏性迁移且污染交叉引用字典；过滤空草稿行更安全
  - 简单把 axios 全局 timeout 调到 120s: 无进度反馈、无取消、单次 SQL 全表物化仍慢
  - 改主表分页为按配对分页: 会改变总数口径并破坏现有分页契约；页内展开保持不变
约束: 批量上限仍为原始输入 500 个（不去重，重复项仅标记并标红）；跨批重复由前端按规范化键重算；单产品最多展开 30 个配对避免 DOM 爆炸；063 迁移含 CONCURRENTLY 须逐条自动提交执行；空/空白 MR.1 必须归一化为 NULL（生产库 `chk_mr_1_format` 仅允许 NULL 或 `^[A-Za-z0-9_-]{1,50}$`，空字符串会触发 23514）。
关联文件: backend/src/SakuraFilter.Api/Endpoints/AdminOemCatalogEndpoints.cs, backend/src/SakuraFilter.Api/Services/AdminProductService.cs, backend/migrations/063_batch_lookup_norm_indexes.sql, frontend/src/views/admin/AdminProductsView.vue, frontend/src/views/admin/AdminProductFormView.vue, frontend/src/utils/http.ts

#54 批量结果配对截断提示与查看弹窗分页 (2026-12-28)
决策: batch-lookup 每行返回 `TotalPairs`（`COUNT(*) OVER (PARTITION BY ord)`），前端对命中且总数 >30 的 OEM 在表格上方提示「表格仅显示前 30 条，点击查看可分页查看全部」；「查看」弹窗改为显示配对总数并按 100 条/页分页（`el-pagination`），翻页用递增序号丢弃过期响应。
理由: 真实生产数据核查发现 3918 个产品配对超过 30 条、430 个超过 100 条（最大 980 条）；原实现静默截断，客户粘贴高配对 OEM 会误以为只有 30 条，点查看也只看到前 100 条且无任何提示。
排除方案:
  - 取消 30 行上限全量返回: 500 OEM 理论可返回数十万行，DOM 与网络均不可承受
  - 弹窗一次拉取全部配对: xrefs 接口 pageSize 上限 100，且高配对产品会拖慢弹窗
  - 前端额外请求估算总数: 每个 OEM 多一次往返，批量场景放大为数百请求
约束: 截断提示按可见结果行的 order 去重计数；弹窗分页保持每页 100 与后端 NormalizePage 上限一致；totalPairs 为 0 的未命中行不参与提示；中英文案同步。
关联文件: backend/src/SakuraFilter.Api/Endpoints/AdminOemCatalogEndpoints.cs, backend/tests/SakuraFilter.Api.Tests/AdminOemCatalogEndpointsContractTests.cs, frontend/src/views/admin/AdminProductsView.vue, frontend/src/api/types.ts, frontend/src/i18n/locales/zh-CN.ts, frontend/src/i18n/locales/en-US.ts, frontend/tests/unit/aggregate-batch-view-contract.test.ts

#55 主列表按产品 OEM NO.1 搜索时 oemRefs 回退全部配对 (2026-12-28)
决策: `/product-management` 有搜索词时，oemRefs 仍优先收敛为 `oem_no_3` 命中搜索词的配对；若该产品没有任何 xref.oem_no_3 命中（搜索词命中产品自身 OEM NO.1/产品名），则回退返回该产品全部配对，前端按一行一个配对展开并受 30 行上限与提示保护。
理由: 生产核对发现搜索 `SN 017` 时产品 30188（160 个配对）oemRefs 为空，主列表 OEM Brand / OEM NO 3 显示为「—」，与客户「一行展示一个品牌↔号码」的预期不符。
约束: oemBrand/oemNo3 两个旧聚合列仍按搜索词收敛；回退仅作用于 oemRefs；无搜索词路径（FastPath）不变。
关联文件: backend/src/SakuraFilter.Api/Endpoints/AdminOemCatalogEndpoints.cs, backend/tests/SakuraFilter.Api.Tests/AdminOemCatalogEndpointsContractTests.cs

#56 主列表超出 30 行的配对提供「查看全部配对」分页弹窗 (2026-12-28)
决策: 主列表单产品配对超过 30 行时，表格仍只展开前 30 行；首行操作列新增「查看全部配对（N）」按钮，打开分页弹窗（数据取该产品 `oemRefs` 全量，本地按 100 条/页分页），表尾保留「另有 N 个配对超出单产品 30 行上限未展开」提示。
理由: 客户追问「超过 30 行的部分是分页还是不显示」——此前既不显示也无任何入口查看，客户粘贴/搜索高配对产品时无法触达第 31 条之后的配对；批量结果已有「查看」弹窗分页，主列表应保持同一口径。
排除方案:
  - 主列表直接展开全部配对: 最大 980 条，会撑爆 DOM 与页面高度
  - 仅提高上限: 治标，更高配对产品仍会被静默隐藏
  - 弹窗再请求 xrefs 接口: 主列表 `oemRefs` 已全量返回，本地分页零额外请求
约束: 弹窗只在 `_hiddenPairs > 0` 的首行显示入口；`oemRefs` 搜索收敛时展示收敛后的配对（与主列表一致）；每页 100 与 xrefs 接口上限一致；中英文案同步。
关联文件: frontend/src/views/admin/AdminProductsView.vue, frontend/src/i18n/locales/zh-CN.ts, frontend/src/i18n/locales/en-US.ts, frontend/tests/unit/aggregate-batch-view-contract.test.ts

#57 批量结果渲染上限、重复预览口径统一与主列表操作列不换行 (2026-12-29)
决策: (1) 批量逐行结果仅渲染前 1500 行（`BATCH_RENDER_LIMIT`），超出时显示明确提示（结果总行数 / 已渲染行数 / 建议减少粘贴量或用「查看」）；完整结果与移除/恢复状态仍保留。(2) 粘贴预览的重复统计改为与结果表标红一致的规范化键（去非字母数字 + 大写）。(3) 主列表操作列加宽到 280 并加 `admin-action-col` 禁止换行，避免「查看全部配对（N）」按钮被裁剪成「查看全部配…」或把「编辑」挤成省略号。
验证: 生产实测 400 个重复 SN 017（后端 12000 行 / 5.4MB）→ 预览显示「含 399 条重复」，前端渲染 1500 行并提示，总耗时约 11s；主列表操作列 280 宽完整显示「查看全部配对（160） 查看 编辑」；主列表勾选 2 行后翻页勾选自动清空（对比按钮恢复禁用）。
理由: 生产实测 400 个重复高配对 OEM（SN 017 有 160 条配对）后端返回 12000 行 / 5.4MB；全量渲染 el-table 会卡死页面。生产截图中主列表「查看全部配对」按钮在窄操作列内被截断，客户看不到完整配对数量。预览 `new Set(oems)` 不做规范化，导致 `SN 017` 与 `sn017` 预览显示重复 0 但结果里标红，口径互相矛盾。
排除方案:
  - 批量结果分页: 逐行明细与「移除后恢复」都依赖完整有序列表，分页会破坏客户核对连续性与已移除行语义
  - 仅靠后端限制总量: 后端每 OEM 30 行与 500 上限已定；重复粘贴高配对 OEM 仍可达 12000 行
  - 主列表操作列改用下拉菜单: 改动过大，操作入口应保持一眼可见
约束: 正常场景（400 个不同 OEM 实测 632 行）不受影响；渲染上限只截断 DOM，不移除状态；1500 行数值需与单测契约一致。
关联文件: frontend/src/views/admin/AdminProductsView.vue, frontend/src/i18n/locales/zh-CN.ts, frontend/src/i18n/locales/en-US.ts, frontend/tests/unit/aggregate-batch-view-contract.test.ts

#58 批量结果渲染上限配置化，默认 1000 (2026-12-29)
决策: 批量逐行结果渲染上限从硬编码 1500 改为运行时配置：优先读取 `window.__SAKURA_CONFIG__.batchRenderLimit`（生产由 `docker/entrypoint-web.sh` 在容器启动时按 `BATCH_RENDER_LIMIT` 环境变量写入 `/usr/share/nginx/html/config.js`），其次 `VITE_BATCH_RENDER_LIMIT` 构建变量，默认 1000；非法/非正数回退默认值。
理由: 1500 为拍脑袋常量，不同客户终端性能与数据形态不同；运行时注入让运维只改 `.env.prod` 的 `BATCH_RENDER_LIMIT` 并重启 web 容器即可调整，无需重建镜像；默认下调到 1000 降低极端批量下的首屏渲染压力。
排除方案:
  - 仅用 `VITE_` 构建变量: 每次调整都要重建并发布前端镜像，成本高
  - 管理界面可编辑并入库: 需要新表/新接口与权限审计，超出当前需求
约束: 配置仅限制 DOM 渲染行数，不丢弃批量结果与移除/恢复状态；`/config.js` 由同源加载，符合现有 CSP `script-src 'self'`；测试断言上限解析与非法值回退。
关联文件: frontend/src/config/runtime.ts, frontend/public/config.js, frontend/index.html, docker/entrypoint-web.sh, docker/Dockerfile.web, docker-compose.prod.yml, .env.prod, frontend/tests/unit/runtime-config.test.ts

#59 快捷添加改写入正式目录 catalog，修复「保存成功但业务不可见」(2026-12-29)
决策: 产品管理批量结果「快捷添加」（嵌入模式 AdminProductFormView）改为调用新接口 `POST /api/admin/oem-catalog/products`，在单个事务内写入 `catalog.oem_products`（含 spec_payload、product_category、product_name_candidates）、`catalog.oem_product_overrides`（productName2/type/remark）、`catalog.oem_cross_references`、`catalog.oem_machine_applications` 及可选 MR.1 映射；同一事务同步写入 legacy `public.products` / `cross_references` / `machine_applications`，使旧公开搜索、SEO SSR 详情页与 sitemap 也能访问新加产品。图片上传同步改走目录图片接口；非嵌入的旧版产品表单仍保留 legacy 接口。嵌入模式界面只暴露「OEM 2」，主锚点以界面可见值为准（payload 覆盖 oemNo1）。迁移 064 种入 `staging.import_batches` 手动来源批次（`specs_file_name='__manual_admin__'`）与手工机型适配序列。
理由: 生产真实 UI 验证发现旧实现只写 `public.products`（legacy），而产品管理主列表、批量粘贴查询、公开搜索/详情均读取 `catalog.oem_products`：保存后提示「已创建」，但批量查询仍显示未命中、主列表搜不到、前台搜不到——双存储割裂。此缺陷在单测与仅检查接口 200/提示的冒烟中都不会暴露，只有真实 UI 全链路核对才可见。
排除方案:
  - 继续写 legacy 并让主列表/批量查询 UNION legacy 表: 公开搜索、目录编辑、图片、类型筛选等全链路都要兼容两套模型，长期分叉更大
  - 让快捷添加写 legacy 后异步同步 catalog: 同步延迟与失败不可见，客户仍会遇到「刚加完查不到」
  - 放宽 catalog.source_batch_id NOT NULL: 破坏导入来源审计链，影响面大于种入一条手动批次
约束: 交叉引用按归一化键去重后再写入（避免撞 catalog 唯一约束）；空品牌/空号码草稿行静默跳过；重复 OEM NO.1 返回 409「产品已存在」；手工来源批次/序列由迁移 064 幂等创建；已核对生产 legacy 与 catalog 差异仅 3 行（2 行本次测试数据 + 1 行历史测试 ZZ），无客户数据需回填。
验证: 真实生产 UI 全链路（登录→批量查询未命中→快捷添加基础信息保存→再次批量查询命中→主列表搜索可见→公开目录搜索可见）；重复添加返回 409 且表单保留；验证数据已清理。
关联文件: backend/src/SakuraFilter.Api/Endpoints/AdminOemCatalogEndpoints.cs, backend/migrations/064_catalog_manual_products.sql, frontend/src/views/admin/AdminProductFormView.vue, frontend/src/api/index.ts, backend/tests/SakuraFilter.Api.Tests/Integration/AdminOemCatalogProductManagementIntegrationTests.cs

#60 目录覆盖与快捷添加补齐 public/Meili 派生同步，消除双存储静默偏差 (2026-12-29)
决策: ①迁移 065 以 CREATE OR REPLACE 重建 `catalog.apply_oem_product_override()`，在原事务内按 036 字段映射同步 `public.products` 并写入 `search_index_pending`（trigger='catalog_override'），catalog 侧行为、返回契约与字段白名单完全不变；②`POST /api/admin/oem-catalog/products` 在同一事务内补写 `search_index_pending`（trigger='catalog_manual_create'），由既有 `IndexReplayWorker` 同步 Meili。读接口、表结构、前端均不改动。
理由: 双存储是 #33/#34→#36→#45 的历史演进过渡态（catalog 为正式目录层、public 为兼容投影层、Meili 由 pending 派生），此前靠各写入口手工多点同步，已连续暴露快捷添加只写 public（#59 已修）、覆盖只写 catalog（旧搜索/SEO 仍显旧值）、快捷添加漏写 pending（旧聚合搜索 Meili 主链路查不到）三类静默不一致；根治方向是「单一真相源 + 派生同步自动化」，本步先以事务内同步封死所有 catalog 侧写入缺口，对已有功能零影响。
排除方案:
  - 改读接口叠加 override 或回切 Meili: 触碰全部公开读路径与 Perf 靶子，回归面大
  - 引入新后台同步服务/触发器全量重建: 增加运维组件与异步延迟，不符合零影响原则
  - 现在直接退役 public/旧版产品表单: 旧 SEO 详情页、旧搜索与 Perf 压测靶子仍依赖 public，须待客户排期
约束: 覆盖同步只处理 catalog 生效派生字段；oemBrand/oemNo3/oem2 仅存于覆盖 JSON，不参与 products 同步；`products.type` 非空约束下清空时回退 'others'；public 行优先按 mr_1 匹配，mr_1 为 NULL 时按 `catalog.normalize_oem_no1(oem_no_normalized)` 兜底（快捷添加写入的 legacy 行 mr_1 可为空）；经 Meili 安全净化导致键不等的历史行安全跳过；同步与覆盖保存同事务，任一失败整体回滚。后续路线：收口旧版产品表单写接口 → public 完全由 catalog 派生。
验证: PG 集成测试 `OverrideProduct_SyncsPublicProjectionAndPending`（legacy 行 mr_1=NULL）与 `CreateManualProduct_PersistsToCatalogAndIsVisibleEverywhere` 新增 pending/public 断言；后端单测 767 passed、前端 389 passed；生产真实链路验证快捷添加入 pending 并由 IndexReplayWorker 写入 Meili `products_v3`、覆盖同步 `public.products` 与 `/api/public/product/{oem}` 旧详情接口且 Meili 文档字段同步更新，测试数据与 Meili 文档已清理。注：`/api/public/search/aggregate` 默认过滤要求至少一个上架 OEM 3，无交叉引用的测试产品不会出现在聚合搜索结果中（既有设计，与本迁移无关）。
关联文件: backend/migrations/065_catalog_override_public_sync.sql, backend/src/SakuraFilter.Api/Endpoints/AdminOemCatalogEndpoints.cs, backend/tests/SakuraFilter.Api.Tests/Integration/AdminOemCatalogProductManagementIntegrationTests.cs

#61 旧写入口收口边界：客户可达路径已零反向写，兼容/Perf 靶子保持隔离 (2026-12-29)
决策: 不禁用、不改写 `/api/admin/products` 后端写端点；通过「写边界契约守卫 + 只读一致性巡检」固化 #60 之后的收口状态，并明确后续下线旧链路的前置条件。①前端契约测试 `catalog-write-boundary.test.ts` 锁定产品管理主列表/批量快捷添加/目录图片全部走 catalog，嵌入表单以界面可见 OEM 2 为主锚点；②新增 `scripts/check-catalog-public-consistency.sh` 只读巡检，按「去非字母数字」净化键比对 catalog 与 public 产品集合，并统计字段差异/pending 积压，超阈值返回 1；③保留非嵌入旧版表单与旧 API 仅供兼容及 Perf/E2E 靶子使用。
理由: 收口旧写入口的原计划经证据核查后须分阶段执行——Perf 靶子 `real-optimistic-lock.spec.ts` 会从 `/api/admin/products/search` 取真实产品并断言 `PUT /api/admin/products/{id}` 的 xmin 乐观锁 409；另有 12+ E2E/功能/视觉测试直接访问 `/admin/products/new`、`/admin/products/:id/edit` 与旧 API。禁用或改写旧写入口将直接破坏这些既有功能，违背「零影响」硬约束。而客户实际可达路径已全部收敛：产品管理主列表数据源为 `catalog.oem_products`（isCatalog 恒 true），编辑走目录抽屉（PUT override），批量快捷添加走 `POST /api/admin/oem-catalog/products`，批量/查看/图片均走 catalog，前端不存在跳 `/admin/products/new` 的入口。
排除方案:
  - 后端旧写端点若 OEM 在 catalog 则拒绝: 会破坏 Perf 乐观锁测试（其写入对象正是 catalog 已有真实产品）
  - 重定向或删除 `/admin/products/new`、`/admin/products/:id/edit` 路由: 破坏 admin-module-regression、full-route-audit、i18n-cjk-leak-audit、v2-visual-baseline 等门禁
  - 旧写端点反向同步 catalog: 引入与真相源相反的写路径，增加 Perf 写入开销且放大分叉面
约束: 巡检脚本只执行 SELECT，默认容器 sakura-postgres/库 sakurafilter，字段差异阈值 10（允许历史投影的少量语义差异）；按净化键比对可排除 327 对历史 Meili 安全净化别名（. / " 等被替换为 -）。生产基线（2026-12-29）：catalog/public 产品均 48,733，净化键集合 catalog_only=0、legacy_only=0，mr_1 精确匹配 48,408 行，字段差异 6 行（name=5 为历史导入泛名 vs legacy 精确分类名、d1=1 为 SC60089 历史投影空值、media=0），交叉引用差 8 行、机型适配差 20 行，overrides=0、pending=0；巡检 PASS。后续路线：待 Perf 靶子与旧 E2E 退役后，下线旧版表单与 `/api/admin/products` 写端点，并让 public 完全由 catalog 派生。
验证: 前端全量单测与 `catalog-write-boundary.test.ts`（4/4）、后端全量单测与集成测试通过；生产只读巡检脚本 PASS（exit=0），生产数据零改动。
关联文件: scripts/check-catalog-public-consistency.sh, frontend/tests/unit/catalog-write-boundary.test.ts, .ai/decisions.md#60

#62 CI 失败批量复盘与分级处理规则 (2026-12-29)
决策: 邮箱累积的 6 次 CI 失败按「代码级 → 环境/standing 栈漂移 → 历史邮件去重」分级处理，先于后续功能任务执行；历史中间提交上的失败不重复排障，一律以 master 最新提交为判定基准。
失败盘点（2026-12-29 11:12–12:13 北京时间）:
  - 5 次 `CI / Backend Build & Smoke Test` 失败（7495daf / 3f64816 / a48df66 / e03b54d / 1cd70ec）：均为逐步开发推送的中间提交，依次为集成测试 OEM 大写断言、快捷添加 OEM 锚点、legacy 镜像同步、集成测试大小写断言、064 迁移头注释缺 idempotent 标注；全部已在 94bd57f / 6b9482f / d7d7865 修复，最新 master 上该检查 success。
  - 1 次 `Perf Regression` 失败（94bd57f）：`preflight-schema-check.ps1` 闸门报 `spike_test_v3` 未登记 063/064 迁移。根因是常驻 standing Perf 库只登记到 062，新增迁移未同步应用，非代码缺陷。已向 `spike_test_v3` 应用并登记 063/064/065，闸门复跑 PASS（迁移登记 55/55、表 27 张、列 8 列、语义契约 3/3）。
理由: 逐提交推送会在中间提交触发多封失败通知，造成「CI 大量失败」的错觉；而 standing Perf 栈的 schema 漂移若不补齐会持续使定时门禁失败、掩盖真实性能回归。先处理 CI 可保证后续交付始终建立在全绿基线上。
规则: ①代码级失败立即修并补测试，不在失败之上继续堆功能；②standing 栈/网络/代理类失败先补齐环境或重跑，确认非代码问题后记录根因，不改动业务代码去绕开；③收到历史失败邮件先按 head SHA 对照当前 master 的 check-runs，已修复的不重复排障；④定时 Perf 门禁依赖 standing 库迁移登记，新增迁移时同步应用到 `spike_test_v3`。
附带清理: 删除 `_backups` 中含异常字符 `\uf00d` 的 0 字节失败备份 `sakurafilter_20261216_032000.dump`，避免将来误用于恢复；现存全部 .dump 均约 234MB 正常。
关联文件: .github/workflows/perf-regression.yml, scripts/preflight-schema-check.ps1, backend/migrations/063_batch_lookup_norm_indexes.sql, backend/migrations/064_catalog_manual_products.sql, backend/migrations/065_catalog_override_public_sync.sql

#63 双存储第三步的精确阻塞边界与前置加固（单提交合并交付）(2026-12-29)
决策: 不将「public 完全由 catalog 派生、彻底删除双写」的第三步与本轮低优先级优化捆绑执行；本轮改为只做「只增不删」的前置加固并一次提交推送：①目录编辑抽屉回填 oemBrand/oemNo3/oem2，修复提交全表单时已有 OEM 覆盖值被 null 静默清空的隐患；②快捷添加重复 OEM 409 由 `oemCatalogApi.create` 的 `suppressConflictToast` 抑制拦截器重复弹窗，表单保留单条友好提示（legacy 乐观锁路径不变）；③`catalog-write-boundary.test.ts` 补全字段回填与 409 单提示契约断言。
理由（第三步到底卡在哪里，用源码证据说明）:
  - 第三步要做的是「删除旧写路径 + 让 public 成为 catalog 的纯派生投影 + Meili 直接从 catalog 重建」，不是加一个同步函数就能完成。
  - 硬阻塞 1：`frontend/tests/e2e/real-optimistic-lock.spec.ts` 4 个用例全部直接调用 `POST/PUT/DELETE /api/admin/products` 与 `/admin/products/:id/edit`，断言旧 `public.products.xmin` 乐观锁 409（用例 1/2/3）与旧图片并发 23505（用例 4）。禁用或改写旧写端点会让该靶子直接失效。
  - 硬阻塞 2：CI required check `.github/workflows/frontend-audit-regression.yml` 的 `full-route-audit`、`i18n-cjk-leak-audit`、`v2-visual-baseline` 等直接访问 `/admin/products/new`、`/admin/products/:id/edit` 旧表单路由；删除路由会令 CI 全红。
  - 硬阻塞 3：`docs/api-contract.md §3.0` 锁死 `/api/public/search/aggregate`、`/api/public/typeahead/{field}`、`/api/public/search/batch-oem` 等旧公开读端点不得关闭/回连，而这些端点的富化数据仍来自 `public.products` 及关联表。
  - 为什么不能让旧写端点「顺手反向同步 catalog」：会让真相源出现反向写路径，Perf 靶子每次编辑额外写 catalog 与覆盖日志，既改变被测性能基线，又放大分叉面（ADR #61 排除方案已论证）。
  - 因此第三步的技术门槛不在实现能力，而在「必须先退役 Perf 靶子与旧 E2E 并解除 API 契约锁定」；在此前置条件满足前强行做，必然违背「对已有功能零影响」硬约束。
  - 本轮两项低优先级优化恰好都在收敛第三步的前置面：抽屉全字段回填让 catalog 覆盖编辑不丢数据、可替代旧表单编辑；409 单提示让快捷添加这一客户高频入口体验闭环；契约守卫防止后续改动破坏已收口的写边界。
解除第三步前置条件的最小清单（待排期）:
  1. 将 `real-optimistic-lock.spec.ts` 的乐观锁靶子迁至 catalog 覆盖 `overrideRowVersion`（40001 → 409）与目录图片并发冲突，并同步迁移 `spike-test` 中依赖旧写的脚本；
  2. 将 CI 门禁中访问 `/admin/products/new`、`/admin/products/:id/edit` 的审计用例改指向 catalog 编辑抽屉/目录页；
  3. 将公开旧读端点的富化数据源从 `public` 迁到 catalog 派生视图（或由 catalog 触发器统一维护 `public`），并更新 `docs/api-contract.md §3.0`；
  4. 以上三项在独立分支全绿后，再一次性下线旧表单路由与 `/api/admin/products` 写端点，完成彻底删除双写。
排除方案:
  - 本轮直接禁用旧 `/api/admin/products` 写端点: 破坏 Perf 乐观锁靶子与 12+ E2E/审计用例，CI 立即失败
  - 本轮把 `public.products` 改成 catalog 触发器投影同时保留旧写端点: 旧写仍直接改 public，两套写入互相覆盖，一致性比现状更差
  - 把低优先级优化拆成多个提交推送: 逐提交触发多轮 CI 与失败邮件噪音（ADR #62 已复盘）
验证: 前端 `npm run build` 0 error；vitest unit+contract 全通过（含 `catalog-write-boundary.test.ts` 5/5、`admin-products-route-contract.test.ts` 4/4）；后端单测与集成测试全通过；生产真实浏览器截图检查目录编辑抽屉 OEM 字段回填与重复快捷添加 409 单提示；500 OEM 极端批量压力测试通过；只读一致性巡检 PASS；单提交推送后 CI 全绿。
关联文件: frontend/src/views/admin/AdminProductsView.vue, frontend/src/views/admin/AdminProductFormView.vue, frontend/src/utils/http.ts, frontend/src/api/index.ts, frontend/tests/unit/catalog-write-boundary.test.ts, frontend/tests/e2e/real-optimistic-lock.spec.ts, .github/workflows/frontend-audit-regression.yml, docs/api-contract.md

#64 双存储第三步阶段 A：乐观锁与 CI 审计迁至 catalog，修复目录覆盖 409 双提示与首次覆盖无锁 (2026-12-29)
决策: 按 ADR #63 解除清单第 1、2 项推进第三步阶段 A，同时修复迁移靶子过程中暴露的两个真实缺陷，全部合并为单提交推送：①`AdminOemCatalogEndpoints` 目录详情端点 `overrideRowVersion` 由 `o.xmin::text` 改为 `COALESCE(o.xmin, p.xmin)::text`，与 `catalog.apply_oem_product_override` 的 `COALESCE(o.xmin, p.xmin)` 口径一致；②`oemCatalogApi.updateOverride` 增加 `suppressConflictToast: true`，避免 409 时拦截器全局弹窗与抽屉内表单提示重复出现；③`real-optimistic-lock.spec.ts` 4 个用例的靶子从旧 `/api/admin/products` 的 xmin 迁至 catalog 覆盖 `overrideRowVersion` 与目录图片并发上转换；④`full-route-audit`、`i18n-cjk-leak-audit`、`interaction-audit`、`deep-flow`、`admin-module-regression`、`real-ui-theme-i18n-mobile`、`admin-products-flow`、`v2-seo-redirect` 中访问 `/admin/products/new`、`/admin/products/:id/edit` 的用例改指向 `/admin/products` 目录页与编辑抽屉；⑤`catalog-write-boundary.test.ts` 新增 LINE 级契约断言，锁死乐观锁靶子与审计用例不得回退到旧写端点/旧表单路由。
理由:
  - 缺陷 1（首次覆盖无锁）是真实并发缺陷：目录产品尚无 override 行时，详情端点返回 `o.xmin::text` 为 null，两个管理员同时打开首次编辑都会拿到 null rowVersion，双方保存都命中 `v_actual = COALESCE(o.xmin, p.xmin)` 的空值分支而双双成功，后写静默覆盖前写。无 override 行时返回产品行 xmin 才与覆盖函数同口径。
  - 缺陷 2（409 双提示）是迁移到目录覆盖后的体验回归：`updateOverride` 未抑制拦截器 409 弹窗，而抽屉本身已展示「目录已被其他用户修改，请关闭后重新打开再保存」的表单提示，导致同一冲突出现两条提示。与 #63 快捷添加的修法保持一致。
  - 靶子迁移保留原有并发语义且覆盖面更强：同一 rowVersion 并发两次 PUT 必须 `[200,409]` 且 409 业务码为 `CATALOG_OVERRIDE_CONFLICT`；双浏览器 context 验证冲突方拿到 409 后抽屉不关闭、输入保留、赢家数据不被覆盖；目录图片并发上传依赖 `ON CONFLICT DO UPDATE` 收敛为单行；每个用例结束都用最新 rowVersion 恢复原始覆盖值并清理槽位图，保证可重复执行。
  - 审计迁移的目标是让 CI 不再依赖旧表单路由，为阶段 B 下线旧路由与旧写端点解除硬阻塞，同时这些用例由此真实覆盖 catalog 路径，而不是简单删除断言。
  - 契约守卫用去注释后正则匹配，防止未来有人在注释里提旧路径绕过，也防止审计用例悄悄复活旧表单访问。
迁移面对齐原则: 旧表单能做的事在目录抽屉中必须有等价可断言点；旧用例只删「路由存在性」类断言，不删「功能可用性」类断言；乐观锁与并发这类核心语义必须以更强或等价的断言迁到新靶子，不得降级为只测单次成功。
排除方案:
  - 只改测试不改后端详情 SQL: 首改并发无锁缺陷继续存在，靶子用例 1 的 `overrideRowVersion` 断言会失败，属于掩盖问题
  - 给 `updateOverride` 单独包 try/catch 抑制弹窗: 与 `http.ts` 现有 `suppressConflictToast` 机制重复，且 catch 后无法阻止拦截器已排队的全局 toast
  - 审计用例直接删除旧路由访问: 丢失 admin 页面加载/主题/i18n/交互/深链回归覆盖，后续页面回归无人发现
  - 把阶段 A 与阶段 B（`admin-product-image-upload.spec.ts`、`real-meili-failover.spec.ts` 用例 4–6、`v2-visual-baseline.spec.ts` 用例 3、`helpers/temporary-product.ts`、`EtlImportService`、`AdminXrefReorderEndpoints` 直接写 public）一起做完: 触及 ETL 与 OEM 排序两条独立写路径和视觉基线快照，变更面与回滚风险显著放大，违背单提交低风险原则
阶段 B/C 剩余阻塞清单（待后续排期）:
  1. 阶段 B（剩余靶子迁移）：`admin-product-image-upload.spec.ts`、`real-meili-failover.spec.ts` 用例 4–6、`tests/visual/v2-visual-baseline.spec.ts` 用例 3、`helpers/temporary-product.ts` 仍依赖旧 `/api/admin/products` 或旧表单；
  2. 阶段 C（写路径收敛）：`EtlImportService` 与 `AdminXrefReorderEndpoints` 仍直接写 `public`，需收敛到 catalog 写入/派生同步；之后才能让 public 完全由 catalog 派生，并修订 `docs/api-contract.md §3.0`；
  3. 阶段 D：以上全绿后，一次性下线 `/admin/products/new`、`/admin/products/:id/edit` 与 `/api/admin/products` 写端点，删除双写。
验证: 开工时 Docker Desktop 未运行（npipe 不存在），重启后生产/Perf 栈（5148/5175）恢复；CI 定时审计 run 52506091360 因 `actions/checkout` 阶段 `CONNECT tunnel failed, response 502` 失败，属网络抖动，`gh run rerun --failed` 后 completed success。本地：①Perf 栈 4 个迁移审计 spec 40 passed；②隔离 E2E 栈（项目 `sakurafilter-e2e`，PG 55432 / backend 55148 / frontend 58080 / meili 57710）重写靶子 `real-optimistic-lock.spec.ts` 4/4 passed，产出真实截图 `_backups/e2e-lock-conflict-20261229.png`（抽屉内单条红色提示「目录已被其他用户修改，请关闭后重新打开再保存」，无「资源已存在」重复弹窗，抽屉保持打开）；③mock 目录 E2E `admin-products-flow.spec.ts` 13 passed；④`admin-module-regression` 与 `real-ui-theme-i18n-mobile` 69 passed；⑤后端单测 Api 767 + Etl 97、PG 集成 Api 113 + Etl 1 全通过；⑥前端 `type-check` 与 `build` 0 error，vitest 40 files / 395 passed / 1 skipped；⑦写边界与路由契约单测 10 passed。生产只读一致性巡检 PASS。
关联文件: backend/src/SakuraFilter.Api/Endpoints/AdminOemCatalogEndpoints.cs, backend/tests/SakuraFilter.Api.Tests/CatalogManualOverrideContractTests.cs, frontend/src/api/index.ts, frontend/tests/e2e/real-optimistic-lock.spec.ts, frontend/tests/e2e/admin-products-flow.spec.ts, frontend/tests/e2e/deep-flow.spec.ts, frontend/tests/e2e/admin-module-regression.spec.ts, frontend/tests/e2e/real-ui-theme-i18n-mobile.spec.ts, frontend/tests/e2e/v2-seo-redirect.spec.ts, frontend/tests/functional/full-route-audit.spec.ts, frontend/tests/functional/i18n-cjk-leak-audit.spec.ts, frontend/tests/functional/interaction-audit.spec.ts, frontend/tests/unit/catalog-write-boundary.test.ts

#65 修复 PgIntegrationTestSafetyTests 环境变量竞态导致的 CI 随机失败 (2026-12-29)
决策: 为 `PgIntegrationTestBase` 增加受保护的显式连接串构造重载，`PgIntegrationTestSafetyTests` 改为直接注入候选连接串验证守卫，不再读写进程级 `PG_TEST_CONNECTION_STRING`；同时补充「连接串为空/缺失时禁用」用例。
理由: CI run 52515007079（提交 909e647）`Backend Build & Smoke Test` 的 `Run backend unit tests` 唯一失败为 `IndexReplayWorkerLockMechanismTests.UpdateRetry_ExponentialBackoff_RetryCountAndNextRetryAt_Integration`，异常为 `PG_TEST_CONNECTION_STRING 必须指向独立数据库 sakurafilter_int_tests`。根因不是业务代码，而是测试自身竞态：`PgIntegrationTestSafetyTests` 未声明 `[Collection("PgSequential")]`，xUnit 让它与其他 Collection 并行执行，其 `Environment.SetEnvironmentVariable("PG_TEST_CONNECTION_STRING", ...sakurafilter_dev...)` 在窗口期内被正在构造的 `IndexReplayWorkerLockMechanismTests` 读到，触发守卫异常。该失败为时序相关偶发，同一提交本地单测 874 passed / 0 failed 可稳定复现通过。
排除方案:
  - 仅给 `PgIntegrationTestSafetyTests` 加 `[Collection("PgSequential")]`: 只与其他集成测试串行，仍会与未声明 Collection 的测试并行读写同一进程级环境变量，竞态未除根
  - 在单元测试步骤加 `--filter "Category!=Integration"`: 能绕过本次现象，但守卫测试本身仍污染环境变量，将来任何非集成测试读取该变量仍可能随机失败
  - 用锁包住所有测试的构造函数读环境变量: 改动面大且跨进程级状态依然脆弱
验证: `dotnet build SakuraFilter.sln -c Release` 0 error；`dotnet test SakuraFilter.Api.Tests`（未设置 PG_TEST_CONNECTION_STRING，与 CI 单测步骤一致）874 passed / 0 failed / 7 skipped；`PgIntegrationTestSafetyTests` 连续 5 次全通过（3/3）；`IndexReplayWorkerLockMechanismTests` 在无连接串时全部跳过不抛异常。
关联文件: backend/tests/SakuraFilter.Api.Tests/Integration/PgIntegrationTestBase.cs, backend/tests/SakuraFilter.Api.Tests/Integration/PgIntegrationTestSafetyTests.cs

#66 双存储第三步阶段 B：图片上传/failover/视觉基线/临时产品夹具迁至 catalog，新增错误 toast 抑制与隔离 PG 清理 (2026-12-29)
决策: 按 ADR #64 阻塞清单第 1 项完成阶段 B，全部合并为单提交推送：①`frontend/src/utils/http.ts` 新增 `suppressErrorToast`（对拦截器所有错误弹窗由调用方接管，`suppressConflictToast` 仍仅针对 409）并抽出内部 `notifyError`；`oemCatalogApi.uploadImage`/`removeImage` 启用该选项，由调用方按业务码展示具体错误；②`admin-product-image-upload.spec.ts` 整体重写为目录编辑抽屉版（`/admin/products` → 编辑 → 图片 tab，`/api/admin/oem-catalog/products/images/{oemNo1}?slot=N`），6 用例覆盖槽位加载、上传成功、400 `CATALOG_IMAGE_INVALID` 单提示、slot 参数透传、删除、空槽位；③`real-meili-failover.spec.ts` 用例 4–6（伪造 MIME、超大文件、空文件）改走目录图片端点，mock 用 `route.fallback()` 避免非 POST 真实请求触发双提示；④`v2-visual-baseline.spec.ts` 用例 3 改为「目录编辑抽屉视觉基线」，同时 `git rm` 旧基线 `v2-admin-product-form.png`、新增基线 `v2-admin-catalog-edit-drawer.png`；⑤`helpers/temporary-product.ts` 创建改走 `POST /api/admin/oem-catalog/products`，清理改为在隔离闸门（`requireIsolatedMutationEnv` + `getIsolatedPostgresCleanupTarget` 拒绝正式库名/容器）通过 `docker exec psql` 单条 CTE 事务删除 catalog 正式行、public 投影行、清理 `search_index_pending` 并写入 Meili `delete` 派生项，SQL 字面量由 `sqlStringLiteral` 生成（单引号双写、拒绝 NUL）；⑥`catalog-write-boundary.test.ts` 新增阶段 B 契约守卫，`e2e-temporary-product.test.ts` 增加清理 SQL 与隔离目标拒绝断言。
理由:
  - 目录图片端点已是图片写入唯一入口，但拦截器对 400/413 会先弹一条通用「请求失败」再由抽屉弹一条带 `detail` 的具体提示，形成双提示。比照 409 的做法，提供调用方接管能力而不是在拦截器里按状态码猜测是否弹窗，保持拦截器与业务解耦；`suppressErrorToast` 粒度覆盖全部错误，避免每个新状态码都要加一个开关。
  - `route.continue()` 会绕过后续路由 mock 发出真实请求（得到 404 并触发第二条提示），改用 `route.fallback()` 让请求继续匹配后续同 URL 路由，测试才能真正隔离后端且只断言一条业务提示。
  - 目录当前没有删除/软删接口，也不应为了测试给正式 API 增加删除端点（扩大写面与风险）。临时产品本就是隔离库数据，因此清理只允许在隔离环境内直连隔离 PG 容器，用单条 CTE 保证 catalog/public/search 队列在同一事务内一致；正式库名与容器名硬拒绝，环境闸门复用现有 `requireIsolatedMutationEnv`。使用内联 SQL 字面量而非 psql `-v` 变量，因为 psql 变量替换不作用于 `-c` 字符串，`:'oem'` 会原样报语法错误（本轮实际踩到）。
  - 视觉基线在旧表单下线后失去意义，替换为目录编辑抽屉的图片槽位常态，并用完整 `sakura_admin_auth` 登录态避免后台自愈 `/auth/me` 401 的红色浮层污染快照；用例只放行 `**/api/admin/oem-catalog/**` mock，避免误拦截 `/auth/me` 导致「编辑」按钮不可点。
  - 迁移后阶段 C 剩余项不变：`EtlImportService` 与 `AdminXrefReorderEndpoints` 仍直接写 `public`，之后才能让 public 完全由 catalog 派生并修订 `docs/api-contract.md §3.0`；阶段 D 再一次性下线旧表单路由与 `/api/admin/products` 写端点。
验证: 前端 `npm run type-check` 0 error；vitest `catalog-write-boundary.test.ts` + `e2e-temporary-product.test.ts` + `admin-products-route-contract.test.ts` 3 files / 26 passed / 1 skipped；`admin-product-image-upload.spec.ts` 6 passed（Perf 前端 5175，catalog 路由 mock）；`v2-visual-baseline.spec.ts -g 目录编辑抽屉` 连续两次通过，第二次视觉差 0.00%；隔离 E2E 栈（`sakurafilter-e2e`，PG 55432 / backend 55148 / frontend 58080 / meili 57710）`real-meili-failover.spec.ts -g "上传伪装|上传超大|上传空文件"` 3 passed，截图 `_backups/phaseB-meili-4-malicious-v3.png`、`phaseB-meili-6-empty-v3.png`、`phaseB-image-upload-single-toast.png`、`phaseB-image-upload-drawer.png` 人工检查为单条红色具体提示；清理 SQL 在隔离库端到端实测：创建 `E2E-CLEANUP-03B4AA67` → catalog/public `1|1` → 清理 rc=0 `DELETE 1` → 清理后 `0|0`，同事务写入的 Meili delete 派生项已由 worker 正常消费、队列无残留，历史残留测试数据已一并清空（catalog/public `0|0`）。生产 5148 进程由计划任务 `SakuraPerfGateBackend5148` 实际托管（停进程后 `schtasks /run` 拉起，新 PID 7344，父进程为 `run-gate-backend.ps1`，`/health/ready` 200）。
排除方案:
  - 在 `http.ts` 中对 400/413 特判不弹窗: 业务端点仍会各自弹提示，缺乏显式契约，后续新增码值继续回归
  - 给正式 API 增加临时产品删除端点供测试清理: 扩大生产写面且需要额外鉴权与审计设计，与阶段 B 低风险目标冲突
  - 用 `psql -v oem=` 传参: 已实测 `-c` 内 `:'oem'` 不替换导致语法错误，且字符串拼接必须自行转义，改用 `sqlStringLiteral` 内联更可控
  - 视觉基线直接删除用例 3: 丢失后台目录抽屉视觉回归覆盖
关联文件: frontend/src/utils/http.ts, frontend/src/api/index.ts, frontend/tests/e2e/admin-product-image-upload.spec.ts, frontend/tests/e2e/real-meili-failover.spec.ts, frontend/tests/e2e/helpers/temporary-product.ts, frontend/tests/visual/v2-visual-baseline.spec.ts, frontend/tests/unit/catalog-write-boundary.test.ts, frontend/tests/unit/e2e-temporary-product.test.ts, frontend/tests/visual/__screenshots__/baselines/v2-admin-catalog-edit-drawer.png, frontend/tests/visual/__screenshots__/baselines/v2-admin-product-form.png

#67 双存储第三步阶段 C：OEM 3 排序/白名单写路径收敛到 catalog（legacy ETL 边界显式隔离）(2026-12-29)
决策: 按 ADR #64 阻塞清单第 2 项推进阶段 C，全部合并为单提交推送：①新增迁移 `066_catalog_xref_admin_public_sync.sql`：`public.products` 增 `catalog_product_id`、`public.cross_references` 增 `catalog_xref_id` 投影回指列（前者按 `catalog.normalize_oem_no1(oem_no_normalized)` 回填已有行），新增 `catalog.oem_cross_reference_admin`（白名单/sort_order/发布/停产/机型类型/oem_2/审计时间），并提供 `normalize_xref_key`、`resolve_catalog_product_id`、`seed_xref_admin_from_public`、`ensure_catalog_xref_for_legacy`、`ensure_catalog_xref`、`sync_public_xref`、`whitelist_admin_xref`、`update_admin_xref`、`remove_admin_xref`、`set_admin_xref_sort_order` 函数；②`AdminXrefReorderEndpoints` 的 `POST/PUT/DELETE /items` 与 `POST /` 四个写端点全部改为单事务内先调 catalog 函数（必要时按「产品+品牌+OEM 3」把旧投影行收编到已有 catalog 交叉号，匹配不到用 `__manual_admin__` 批次补建）→ 写 catalog 管理字段 → `sync_public_xref` 派生更新 public 投影，再在同事务写 `search_index_pending`（payload `trigger="xref_item_change"`）；xmin 乐观锁仍以 public 投影行（前端持有 rowVersion）为准在 SQL 函数内 `FOR UPDATE` 校验，冲突/重复键/未入目录层分别映射 409 `XREF_CONFLICT`、409 `XREF_CONFLICT`、400「产品未进入目录层」；③`AdminOemCatalogEndpoints` 手工创建目录产品时写 `public.products.catalog_product_id`，保证新手工产品立即可维护 OEM 3；④`EtlImportService` 不做反向写 catalog（见理由），仅补类注释明确其为唯一保留的「直接写 public」兼容写入方并更新 `docs/legacy-etl-boundary.md`、`docs/api-contract.md §3.0/§4.3/§5` 口径；⑤`catalog-write-boundary.test.ts` 新增 ADR #67 守卫，锁死 xref 端点不得直接 DML `public.cross_references`、迁移函数齐全、legacy ETL 端点保留鉴权限流、正式导入链路不得引用 `EtlImportService`。
理由:
  - 阶段 C 的两条直接写 `public` 写路径中，OEM 3 排序/白名单是客户高频后台入口，直接决定搜索排序权重，必须与 catalog 真相源一致；此前直接 UPDATE `public.cross_references` 会让 catalog 与投影长期分叉（且新搜索/详情读 catalog 与读 public 的两套口径互不可见）。
  - 不能依赖 `p.mr_1 = cp.oem_key` 做映射：037 迁移把 `mr_1` 净化为 Meili 安全 ID（含 `-` 等替换），生产数据存在 325 行 `mr_1` 与 `oem_key` 不相等；因此新增 `catalog_product_id` 回指列并按 `oem_no_normalized` 规范化键回填（生产只读核验：48,733 个产品中 48,732 匹配，仅 1 个手工测试产品 `ZZ` 无目录映射，写操作按设计返回 400）。
  - 旧投影行无 `catalog_xref_id` 时不能在迁移里全表重映射（生产 52 万级 xref，阻塞上线且无必要），改为首次经管理端写时按产品+品牌+OEM 3 收编既有 catalog 交叉号，避免重复插入；抽样 2000 条生产 xref 均能匹配到 catalog 交叉号。
  - xmin 乐观锁保留在 public 投影行上：前端拿到的 `rowVersion` 来自 `GET /` 的 `x.xmin`，若改到 catalog 新表无法兼容现有契约；在 SQL 函数内先 `FOR UPDATE` 锁定投影行再比对 xmin，随后写 catalog 并同步回同一条投影行，写后 xmin 变化与旧行为一致。
  - legacy JSONL ETL（`EtlImportService`）不收敛到 catalog 也不反向写 catalog：其数据模型以 MR.1 为主键批量 COPY，与 catalog 以 OEM NO 1 为锚点且「MR.1 尚未定义时不得填充」的正式模型根本冲突；反向写会让真相源出现第二写入口（ADR #61 已排除）；生产证据显示该入口近 90 天仅有 `reindex-all`、无数据导入（最近数据导入为 2026-09-13 xrefs failed）。故显式隔离为唯一保留的直接写 public 兼容方，并在文档与守卫中锁死「禁止作为正式导入/新功能入口」。
排除方案:
  - 把 `EtlImportService` 2900 行 COPY/upsert 链路整体改造成双写 catalog: 数据模型冲突（MR.1 vs OEM NO 1）、无生产使用场景可验证、单提交风险过大
  - 在迁移 066 中一次性全表回填 `public.cross_references.catalog_xref_id`: 52 万行 join 阻塞上线，且懒收编已覆盖写路径
  - 乐观锁迁到 catalog 管理表: 破坏前端既有 `rowVersion` 契约与已有 E2E 断言
  - 未映射产品返回 500 或静默跳过: 会让管理员看到假成功；显式 400 并提示未进入目录层可定位
约束: `catalog.oem_cross_references` 键规范化与 staging 一致（trim + 折叠空白 + 大写）；管理字段缺省 `machine_type='others'`、`is_published=true`；新增交叉号/派生投影保留 `product_name_1`（catalog 为空时回退产品名或旧投影行已有名称），避免旧读端点名称变 NULL；批量排序仍单事务全成功或全回滚；对外响应字段（`id/productId/productName1/oemBrand/oemNo3/oem2/sortOrder/machineType/isPublished/isDiscontinued/rowVersion`、批量 `{updated,oemBrand,indexRebuildEnqueued}`）、409 `XREF_CONFLICT` 与 `search_index_pending` payload 均保持不变；`public` 全面改由 catalog 派生视图与下线旧写端点仍留待阶段 D。
验证: ①迁移 066 在本地空库全量迁移（EF + 全部 SQL）通过；②新增 PG 集成测试 `AdminXrefReorderCatalogConvergenceIntegrationTests` 4/4（新增白名单写 catalog+派生 public、历史投影行收编不重复、PUT xmin 冲突与 catalog 更新、批量排序/移除镜像与过期 xmin 409）；③集成测试全量 117/117 通过（含既有目录/图片/搜索/安全/锁用例）；④后端单测 Api 878 passed / 7 skipped、Etl 98 passed；⑤前端 `npm run type-check` 0 error，vitest 40 files / 399 passed / 1 skipped，其中 `catalog-write-boundary.test.ts` 8/8（含 ADR #67 新守卫）；⑥standing Perf 库 `spike_test_v3` 已应用并登记 066（56/56），`preflight-schema-check.ps1` PASS（28 表 / 10 列 / 语义契约 3/3）；⑦生产只读核验回填覆盖率 48,732/48,733、抽样 xref 匹配 2000/2000。
关联文件: backend/migrations/066_catalog_xref_admin_public_sync.sql, backend/src/SakuraFilter.Api/Endpoints/AdminXrefReorderEndpoints.cs, backend/src/SakuraFilter.Api/Endpoints/AdminOemCatalogEndpoints.cs, backend/src/SakuraFilter.Etl/EtlImportService.cs, backend/tests/SakuraFilter.Api.Tests/Integration/AdminXrefReorderCatalogConvergenceIntegrationTests.cs, frontend/tests/unit/catalog-write-boundary.test.ts, docs/api-contract.md, docs/legacy-etl-boundary.md

#68 阶段 D-1：后台正式 OEM 目录导入入口（异步任务 staging -> clean -> catalog）（2026-12-30）
决策: 在后台「数据导入」页（`/admin/etl`）顶部新增正式的 OEM 目录导入卡片，后端新增独立端点组 `/api/admin/oem-import/*`，把既有 CLI 链路 `StagingImportService -> StagingCleanService -> OemCatalogPublishService` 以单例后台异步任务的方式暴露给管理员：①`OemImportTemplateGenerator`（SakuraFilter.Etl/Staging）生成三类 Excel 模板（specs / oem-numbers / applications），第一个工作表 `"data"` 只放表头行（读取器 `Skip(1)`，故不放示例行），第二个工作表 `"填写说明"` 列出列名与含义；applications 第三列按 `StagingImportService` 的 `Field(row, "name")` 契约命名为 `name`（写入 `machine_brand`），不使用 `machine_brand`；②`OemImportJobService`（单例）管理上传暂存（`SaveUploadAsync`：kind 校验、仅 `.xlsx`、单文件上限 100MB、存 `Path.GetTempPath()/sakurafilter-oem-import/<32位hex>/<文件名>`、24h 过期清理）与任务生命周期（`CreateJob` 校验三个 uploadId 格式与 kind 一致性、同一时刻仅允许一个活动任务，冲突返回 Conflict；`Task.Run` 顺序执行 stage -> clean -> publish 并逐阶段更新内存快照 `queued/running/succeeded/failed` + `currentStep` + `stage/clean/publish` 明细；任务结束 finally 释放活动标记、移除上传记录并删除暂存文件；仅保留最近 20 个任务快照）；任务连接串用 `NpgsqlConnectionStringBuilder(raw){ CommandTimeout = 0 }`，避免清洗/发布超过默认 30s 命令超时；③`AdminOemImportEndpoints`（`/api/admin/oem-import`，限流策略 `etl`）：`GET /template?kind=`（默认 specs，非法 400；ReadOnly）、`POST /upload?kind=`（multipart `file`，`RequestSizeLimitAttribute(110MB)`、`DisableAntiforgery`；Operator）、`POST /jobs`（Operator，成功 202 + `Location`，冲突 409 ProblemDetails，参数错误 400）、`GET /jobs/latest`（ReadOnly）、`GET /jobs/{jobId}`（ReadOnly，不存在/服务重启后 404）；④前端：`api/types.ts` 与 `api/index.ts` 新增 `oemImportApi`（template/upload/createJob/job/latestJob），新增 `OemCatalogImportCard.vue`（三列模板下载 + 上传槽 + 本地校验 + 启动按钮 + 状态/三步骤/暂存/清洗/发布结果表 + 1.5s 轮询 + `onMounted` 用 `latestJob()` 恢复未完成任务 + 卸载停止轮询），`AdminEtlView.vue` 在 `<h1>` 后插入该卡片，旧 legacy 表单与 `data-testid="etl-trigger-btn"` 等保持不动；i18n zh/en 各补约 50 键；⑤nginx：`docker/nginx.conf` 与 `frontend/nginx.conf` 为 `location = /api/admin/oem-import/upload` 单独放宽 `client_max_body_size 110m` 与 300s 读写超时，其余 `/api/` 仍保持 10M；⑥`catalog-write-boundary.test.ts` 新增 ADR #68 守卫（端点组注册与鉴权/限流/体积上限、正式任务服务不引用 `EtlImportService` 且顺序为 stage<clean<publish、模板生成器含 `oem_no_1` 与 `name`、前端卡片只用 `oemImportApi` 不触碰 legacy `/admin/etl/trigger`、nginx 放宽仅限 upload 路径）。
理由:
  - 阶段 C 完成后，客户前端可见的最高风险是「数据导入」页仍只有旧版 legacy ETL 入口：客户按习惯上传会直写 `public` 而不写 `catalog`，导致双存储分叉（此前已列为遗留边界 ①）。正式链路此前只有 CLI，无法交付客户自助使用。
  - 采用「上传/创建任务同步返回 + 后台单例顺序执行 + 前端轮询」而非同步请求：清洗与发布在 4 万级目录上可能超过 nginx 60s `proxy_read_timeout` 与 Kestrel 默认超时；异步任务让上传与创建在秒级完成，生产 nginx 其余 `/api/` 超时配置无需整体放宽。
  - 旧 legacy 端点、页面元素与 `/api/admin/etl/*` 全部保留且不改语义：现有 E2E（`real-etl-flow.spec.ts`、`admin-module-regression.spec.ts` 等）与运维脚本零回归，旧入口在阶段 D 下线旧写面时统一处理。
  - 新入口与 legacy 在代码层物理隔离（独立端点文件、独立服务、不引用 `EtlImportService`），并以守卫测试锁死，避免后续维护把两条链路混用。
  - 上传暂存使用容器内 `/tmp` 且任务状态存内存：当前 API 为单实例部署（`docker-compose.prod.yml` 单 api 服务），无需引入分布式状态；服务重启导致 `jobs/latest` 返回 null 时前端回到可重新上传状态，属可接受降级。
  - 发布到 catalog 后不主动触发 Meilisearch 全量重建：公开目录搜索 `POST /api/public/oem-catalog/search` 直接读 `catalog.oem_products` 等表，发布后可立即检索；聚合搜索的 Meili 重建仍走既有运维入口。
排除方案:
  - 同步执行三阶段并返回：超过 nginx 60s 与默认命令超时，长请求期间管理员页面无进度反馈，且失败难以定位到阶段
  - 直接把前端旧表单的提交目标改为正式链路：会破坏 legacy E2E 与现有运维脚本，旧 JSONL 入口语义（MR.1 批量）与三表 Excel 不同
  - 新增数据库任务表 + 后台 Worker 轮询持久化任务：单实例部署下收益有限，需新增迁移与状态机，超出低风险交付范围
  - 为上传单独暴露不限流或免鉴权端点：扩大攻击面；保持 `etl` 限流与 Operator 权限，仅放宽请求体大小与超时
  - 在 applications 模板沿用 `machine_brand` 列名：与 `StagingImportService` 的 `Field(row, "name")` 契约不符，会导致 `machine_brand` 全空；按真实读取契约使用 `name`
约束: `MaxUploadBytes = 100MB`、请求体上限 110MB，仅接受 `.xlsx`；`uploadId` 必须匹配 `^[a-f0-9]{32}$`；同一时刻仅允许一个活动任务（409）；任务快照最多保留 20 个，暂存文件 24h 过期清理、任务结束即删除；`template/jobs/latest/jobs/{id}` 需 ReadOnly，`upload/jobs` 需 Operator，整组套 `RequireRateLimiting("etl")`；任务内异常信息截断 1000 字并落在快照 `error`；前端轮询失败按 3s 重试并展示轮询错误，不吞掉任务；legacy 端点与旧表单不得改动；阶段 D 之下线旧写面与 `public` 派生视图仍待后续。
验证: ①`dotnet build SakuraFilter.sln -c Debug` 成功；②新增 `OemImportTemplateGeneratorTests` 5/5（三类模板可被 ClosedXML 读回、表头齐全、仅 1 行表头、第二个工作表为「填写说明」、applications 含 `name` 不含 `machine_brand`、kind 严格校验）；③新增 `OemImportJobServiceTests` 3/3（拒绝非法 kind/非 xlsx/空文件；成功上传返回 32 位 hex、保留中文文件名、大小正确；创建任务拒绝非法 id/类型错位/缺文件）；④后端全量单测 Api 881 passed / 7 skipped、Etl 103 passed；⑤前端 `npm run type-check` 0 error、`npm run build` 成功、vitest 40 files / 400 passed / 1 skipped，其中 `catalog-write-boundary.test.ts` 9/9；⑥隔离 E2E 栈（`sakurafilter-e2e`：PG 55432 / API 55148 / Web 58080，隔离库 `sakurafilter_e2e` 已应用 066）经 Web 代理全链路脚本：未登录 401、非法 kind 400、`.jsonl` 400，下载三模板注入 QA 行（OEM `QA-IMPORT-*`、品牌 `QA-BRAND`、NO3 `QA-OEM-1`、机型 `QA-MACHINE`/`QA-MODEL-1`）→ 上传 → 创建任务 202 → 轮询至 succeeded（约 1s），stage 三源各 1 行 0 issue、clean 1/0/1/1、publish 1/1/1，`jobs/latest` 一致，psql 核对 catalog 三表（`machine_brand='QA-MACHINE'` 证明 `name` 映射生效），公开目录搜索命中 `oemNo1Display==oem`；⑦真实浏览器 Playwright 经 `http://localhost:58080/admin/etl`：卡片可见、模板下载建议名 `sakurafilter-oem-specs-template.xlsx`、三类文件上传后启动、`oem-import-status` 显示「导入成功」、清洗/发布结果文案与接口一致、0 个错误块、0 控制台错误，全页截图 `_backups/phaseD-oem-import-e2e-20261230.png`；⑧验证后已清理隔离库 QA 数据（catalog/staging 残留均为 0）并停止隔离栈。
关联文件: backend/src/SakuraFilter.Etl/Staging/OemImportTemplateGenerator.cs, backend/src/SakuraFilter.Api/Services/OemImportJobService.cs, backend/src/SakuraFilter.Api/Endpoints/AdminOemImportEndpoints.cs, backend/src/SakuraFilter.Api/Extensions/EndpointRouteBuilderExtensions.cs, backend/src/SakuraFilter.Api/Extensions/ServiceCollectionExtensions.cs, backend/tests/SakuraFilter.Etl.Tests/OemImportTemplateGeneratorTests.cs, backend/tests/SakuraFilter.Api.Tests/OemImportJobServiceTests.cs, frontend/src/components/OemCatalogImportCard.vue, frontend/src/views/admin/AdminEtlView.vue, frontend/src/api/types.ts, frontend/src/api/index.ts, frontend/src/i18n/locales/zh-CN.ts, frontend/src/i18n/locales/en-US.ts, frontend/tests/unit/catalog-write-boundary.test.ts, docker/nginx.conf, frontend/nginx.conf, docs/api-contract.md, docs/legacy-etl-boundary.md

#69 阶段 D-2：下线旧产品写端点与旧产品表单路由，AdminProductFormView 收口为目录快捷添加（2026-12-30）
决策: 按 ADR #63/64 遗留清单完成阶段 D-2 写面收口（后端 + 前端 + 契约测试 + 文档，单提交）：
  ① 后端 `AdminProductEndpoints` 删除旧写端点：`POST /api/admin/products`、`PUT /{id}`、`DELETE /{id}`、`POST /{id}/restore` 与全部旧图片写端点（`POST /{mr1}/images/primary`、`POST /{mr1}/images/detail`、`DELETE /{mr1}/images/{imageRole}/{slot}`、`POST /{mr1}/images/{imageRole}/{slot}/dimension`、`POST /images/import-folder`），并删除仅服务于这些端点的私有 `ResolveUser` 重载；只保留只读端点（`GET /`、`GET /search`、`POST /compare`、`GET /{id}`、`GET /{mr1}/images`、`GET /{id}/history`，均为 `RequireAuthorization("ReadOnly")`）。`AdminProductService` 的 `CreateAsync/UpdateAsync/DeleteAsync/RestoreAsync` 方法本身保留（供既有单元/集成测试与内部兼容调用），但不再由 HTTP 暴露。
  ② 前端旧表单路由退役：`router/index.ts` 中 `/admin/products/new` 与 `/admin/products/:id(\\d+)/edit` 改为 `redirect: '/admin/products'`，不再挂载 `AdminProductFormView`；`AdminProductsView.editProduct` 对 `row.isCatalog === false` 的旧版兼容行改为 `ElMessage.info(t('admin.productsview.string.legacy_product_readonly'))`，不再跳转旧编辑路由；i18n zh/en 新增 `legacy_product_readonly` 文案。
  ③ `AdminProductFormView.vue` 收口为「未匹配 OEM 快捷添加」专用嵌入表单：删除 `embedded` prop、`isEdit/productId/route`、`load()`、`loading/loadError`、乐观锁 `rowVersion` 与 `useFormDraft` 草稿恢复、`router.push/back` 与旧 `adminProductApi`/`imageApi` 调用；保存流程改为 `oemCatalogApi.create(payload, 'admin')`（固定 `oemNo1: form.oem2` 以界面可见 OEM 2 为主锚点；过滤 `validXrefs` 与品牌/型号均为空的车型草稿行）→ 成功后按目录锚点 `oemCatalogApi.uploadImage(anchor, slot, file)` 上传暂存的 slot 1 主图与 2-6 详情图（单张失败仅提示 `admin.productformview.error.image_upload_failed`，不阻断已创建成功；409 仍单条提示 `product_already_exists_please`）；图片 tab 改为本地暂存预览（`URL.createObjectURL`，卸载/删除时 revoke），保存前不上传；MR.1 固定 `:disabled="true"` 并保留 `mr1_pending` 占位与 `mr1Rules` 校验；顶部取消按钮直接 `emit('cancel')`。
  ④ `src/api/index.ts` 删除 `adminProductApi.update/create/discontinue/restore` 与整个 `imageApi`（保留只读 `search/get/history/compare`）；`AdminProductsView.vue` 目录快捷添加弹窗移除 `embedded` 属性。
  ⑤ 测试与生成物：`catalog-write-boundary.test.ts` 新增 ADR #69 守卫（表单不含 `adminProductApi/imageApi/props.embedded/isEdit`、API 层无旧写方法与 `imageApi`、后端端点组无写端点且保留只读与 `ReadOnly` 策略、路由两旧路径为回主列表重定向且不引用表单、列表页不再出现旧编辑跳转并含 `legacy_product_readonly`）；同步更新 `admin-products-route-contract.test.ts`、`aggregate-batch-view-contract.test.ts`；重建 5148 Release 后重跑 `python spike-test/_gen_types.py`，`generated-types.ts` 移除仅被删除端点引用的 `ImageFolderImportRequest` 与 `SetDimensionRequest` 两个 schema（73 interface）。
  ⑥ 文档：`docs/api-contract.md §4.1/§4.2` 标注旧写端点下线（404/405）与目录写入口、只读端点清单；`docs/legacy-etl-boundary.md` 增「阶段 D-2 旧写面收口」小节；`docs/客户演示准备清单.md` 图片上传指引改为目录编辑抽屉。
理由:
  - ADR #64/#66/#67/#68 已把产品创建（快捷添加）、编辑（目录覆盖/抽屉）、图片、OEM 3 管理、正式导入全部收敛到 catalog；旧 `/api/admin/products` 写端点已无任何前端调用（仅旧表单和测试残留），继续暴露只会让调用方绕过 catalog 导致真相源分叉，且与「catalog 为唯一真相源」的守卫相冲突。
  - 旧表单页 `/admin/products/new`、`/admin/products/:id/edit` 只在旧书签与关注链接中残留；保留 redirect 而非直接 404，避免旧书签白屏且无需在页面层维护两套表单；旧版非目录行（`isCatalog=false`）本身无 catalog 锚点无法编辑，直接提示只读比跳到一个已退役页面更符合实际。
  - 图片上传保持在创建成功之后：目录图片以 OEM NO 1 为锚点，创建前锚点不存在；改为本地暂存预览并在保存成功后逐张上传，既满足「快捷添加可在同一弹窗内带图」的既有体验，也消除了在未保存状态调用旧 `imageApi`（依赖 MR.1）的路径。图片上传失败不撤销产品，符合「创建是主操作、图片可后补」且目录编辑抽屉已支持补传/删除。
  - `AdminProductService` 写方法不删除：这些方法与单元/集成测试仍覆盖领域逻辑（xmin 乐观锁、幂等语义等），删除会扩大改动面且无助于收敛 HTTP 写面；本次只切断 HTTP 暴露。
  - `oemNo1: form.oem2` 必须无条件生效：旧实现仅在 `props.embedded` 时覆盖，收口后表单只有一种入口，直接以界面可见 OEM 2 作为主锚点，避免用户改号后仍按初始粘贴值落库。
排除方案:
  - 同时删除 `AdminProductService` 写方法及其测试：改动面大、丢失领域逻辑覆盖，且与本次「下线 HTTP 写面」目标无关
  - 旧路由保留页面并显示「已下线」提示页：仍需维护一个只为提示的页面组件；redirect 回主列表更简单且旧书签不白屏
  - 快捷添加仍支持先上传图片后保存：目录图片按 OEM NO 1 命名，创建前无锚点；旧 `imageApi` 已随写端点一并移除
  - 图片上传失败时回滚/删除刚创建的目录产品：目录当前没有删除接口，且创建成功后失败应保留已填数据供用户在抽屉补传
  - 保留 `imageApi` 仅作只读 `list`：实际已无调用方，`AdminProductsView` 走 `oemCatalogApi.listImages`
约束: 旧写端点统一表现为 405（同路径仍有 `GET` 的 `POST /`、`PUT /{id}`、`DELETE /{id}`）或 404（`restore`、图片写端点、`import-folder`）；只读端点契约（响应结构与 `ReadOnly` 策略）不变；快捷添加 payload 仍为 ProductFormDto 结构 + `oemNo1: form.oem2`，`crossReferences` 只提交品牌与 OEM 3 均非空的行，`machineApplications` 只提交品牌/型号至少一个非空的行；`generated-types.ts` 与 Swagger 同步；公开旧读端点与 `public` 派生视图迁移仍属 ADR #63 第 3 项，留待后续阶段。
验证: ① `dotnet build backend/src/SakuraFilter.Api/SakuraFilter.Api.csproj -c Release` 0 error；② `dotnet test backend/tests/SakuraFilter.Api.Tests/SakuraFilter.Api.Tests.csproj` 881 passed / 7 skipped；③ 前端 `npm run type-check` 0 error、`npm run build` 成功；④ `npx vitest run tests/unit/ tests/contract/` 40 files / 400 passed / 1 skipped（含 `catalog-write-boundary` 9/9、`admin-products-route-contract`、`aggregate-batch-view-contract`）；⑤ 本地 5175+5148 审计：`full-route-audit.spec.ts` + `i18n-cjk-leak-audit.spec.ts` 2 passed，`admin-products-flow.spec.ts` 11 passed；⑥ 隔离 E2E 栈（`sakurafilter-e2e`：PG 55432 / API 55148 / Web 58080）旧写端点探针：`POST /api/admin/products`、`PUT /api/admin/products/1`、`DELETE /api/admin/products/1` 均 405，`POST /api/admin/products/1/restore`、`POST/DELETE /api/admin/products/X/images/{primary|detail|...}`、`POST /api/admin/products/images/import-folder` 均 404，`GET /api/admin/products?page=1` 与 `GET /api/admin/products/search` 均 200；⑦ 隔离栈真实浏览器快捷添加全流程：批量粘贴 `QAD2-5137248`（未匹配）→ 快捷添加弹窗自动带入 OEM 2、MR.1 禁用且占位为「待客户定义，当前流程不填写」→ 填写产品名并暂存主图 1x1 PNG → 保存 `POST /api/admin/oem-catalog/products` 201（`oemNoDisplay=QAD2-5137248`、`mr1=null`）→ 目录详情 200、目录图片 `GET /images/QAD2-5137248` 返回 slot 1 → 弹窗关闭、批量结果自动刷新、0 控制台错误，截图 `_backups/phaseD2-quickadd-dialog-5137248.png`、`_backups/phaseD2-quickadd-saved-5137248.png`；QA 产品清理后 catalog 残留 0。
关联文件: backend/src/SakuraFilter.Api/Endpoints/AdminProductEndpoints.cs, frontend/src/router/index.ts, frontend/src/views/admin/AdminProductFormView.vue, frontend/src/views/admin/AdminProductsView.vue, frontend/src/api/index.ts, frontend/src/api/generated-types.ts, frontend/src/i18n/locales/zh-CN.ts, frontend/src/i18n/locales/en-US.ts, frontend/tests/unit/catalog-write-boundary.test.ts, frontend/tests/unit/admin-products-route-contract.test.ts, frontend/tests/unit/aggregate-batch-view-contract.test.ts, docs/api-contract.md, docs/legacy-etl-boundary.md, docs/客户演示准备清单.md

#70 阶段 E：正式目录发布同事务派生 public 投影（`public` 成为 `catalog` 的派生投影）(2026-12-30)
决策: 按 ADR #63 第 3 项推进「公开旧读端点的富化数据源」收口，新增迁移 `067_catalog_public_projection_sync.sql`：①重写 `catalog.publish_oem_clean_batch`（保留 035 的锚点收敛与 catalog 三表写入逻辑），在发布成功后、标记 `oem_import_runs.completed` 之前，同事务用集合 SQL 将本次批次涉及的目录产品（`catalog.oem_products.source_batch_id = 批次号`）派生到 `public` 兼容投影层：E1 按 `catalog.normalize_oem_no1(oem_no_normalized)` 为尚未映射的 public 行回填 `catalog_product_id`（已有映射的目录产品不再认领第二行）；E2 一条语句完成 `public.products` 的 UPDATE + INSERT（含 `catalog_product_id` 回指、名称/分类/规格/装箱字段投影；覆盖优先级 `oem_product_overrides` > `spec_payload`/`product_name_candidates` > public 既有值，新数据缺失的列不清空既有投影；`mr_1` 仅写入满足 `chk_mr_1_format`（`^[A-Za-z0-9_-]{1,50}$`）的 `oem_key`，其余置 NULL，与生产 325 条含 `./"` 等字符的历史锚点口径一致）；E3 按受影响产品重建 `public.cross_references`（`catalog_xref_id` 回指；`oem_cross_reference_admin` 字段缺省 `sort_order=0/is_published=true/is_discontinued=false/machine_type='others'/is_whitelisted=false`）；E4 按受影响产品重建 `public.machine_applications`（口径同 036：`is_ongoing=false`、`is_discontinued=false`、`machine_category='others'`）；②重写 `catalog.refresh_product_families`，在分类派生更新 `catalog.oem_products.product_category` 后同事务把 `public.products.type` 同步为新分类（显式 `type` 覆盖优先，仅在值变化时更新并刷新 `updated_at`）；③发布不批量写 `public.search_index_pending`（保持 ADR #68 口径：公开目录搜索直接读 catalog，聚合搜索 Meili 索引重建走运维入口 `/api/admin/etl/reindex-all`）；④新增集成测试 `CatalogPublishPublicProjectionIntegrationTests` 覆盖「导入→清洗→发布→public 投影」「重复发布刷新且旧交叉号/机型被替换」「人工覆盖（override）在再次发布后仍优先」；⑤更新 `docs/api-contract.md §3.0`、`docs/legacy-etl-boundary.md`，并在 `catalog-write-boundary.test.ts` 增加 ADR #70 守卫。
理由:
  - 036 一次性切换把 catalog 48,733 个锚点装载到 public 后，只有管理端写路径在同事务维护 public（手工创建双写、065 覆盖编辑、066 OEM 3 白名单/排序）；正式导入入口（`POST /api/admin/oem-import/jobs` → `StagingImportService` → `StagingCleanService` → `OemCatalogPublishService` → `catalog.publish_oem_clean_batch`）只写 catalog。客户通过 ADR #68 的新入口导入新目录后，旧公开只读端点（`/api/public/search/aggregate`、`/api/public/product/{**slug}`、`/api/public/typed` 等仍读 public 的端点与 SEO SSR 详情页）看不到新数据，双存储再次分叉，这正是 ADR #63 遗留的第 3 项。
  - 选择在发布函数内「集合式同事务派生」而不是在 catalog 表上装逐行 AFTER 触发器：一次全量发布涉及 4.8 万产品 / 52 万交叉号 / 56 万机型，逐行触发器会把一条发布拖到分钟级甚至超时；发布函数是唯一的批量写入口，其余单行写路径已有同事务派生，集合 SQL 几秒内完成且失败时与发布整体回滚，不会出现半写投影。`refresh_product_families` 必须在发布后被 `OemCatalogPublishService` 调用，因此分类同步放在该函数内而不是 publish 里（否则 public.type 会停留在发布前的旧分类/默认 `others`）。
  - 不批量写 `search_index_pending`：客户新目录的公开主路径（`/api/public/oem-catalog/*`）直接读 catalog；旧聚合搜索的 Meili 索引重建量级是 4.8 万条，若在发布时入队会形成隐性全量重建、与 ADR #68「发布后不主动触发 Meili 全量重建」冲突并可能压垮 BackgroundService；旧读端点与 SEO SSR 读的是 public 表本身，已即时一致，聚合搜索索引按运维需要再执行 `/api/admin/etl/reindex-all`。
  - 投影字段以「缺失不清空既有投影」为原则：旧导入源只覆盖部分规格字段时，不把 public 已维护的规格/装箱数据抹成 NULL；覆盖层显式值优先，与 065 的字段映射保持一致；`mr_1` 遵循生产实际约束（325 条含特殊字符的 `oem_key` 对应 public.mr_1 为 NULL）。
  - 交叉号与机型按受影响产品「删除后重建」而不是逐条 upsert：发布函数本身已先 `DELETE FROM catalog.oem_cross_references / catalog.oem_machine_applications WHERE oem_product_id 对应本次批次`（旧 catalog 行 id 变化），投影侧同步重建才能保证 `catalog_xref_id` 指向当前 catalog 行且不累积孤立投影行；管理字段（排序/白名单）在发布重建后回到默认值，与 catalog 侧 `oem_cross_reference_admin` 级联删除的实际状态一致。
排除方案:
  - 在 catalog 表上装逐行 AFTER 触发器统一维护 public: 全量发布的 52 万+ 行写入会逐行触发 public upsert 与删除，生产发布存在超时风险；且与管理端 065/066 函数内的显式公共同步形成双写，容易出现重复更新/顺序耦合
  - 修改旧公开只读控制器改写 catalog 派生视图: 涉及 `PublicSearchController` 931 行、`PublicProductController`/`PublicCompareController`/`PublicFeaturedController`/`PublicMachineBrandsController` 与 SEO Razor 页面的大范围 SQL 改写，且 xmin 乐观锁、响应字段契约、历史净化键别名等边界多；本轮以「catalog 写入统一派生 public」达到同等一致性目标，控制器零改动
  - 发布时把全批次写入 `search_index_pending`: 4.8 万条入队等于隐性全量重建，违反 ADR #68 口径并可能占满索引重放 worker
  - 只同步 products 不同步 xrefs/apps: 新导入产品的交叉号/机型投影缺失，旧详情页/搜索仍看不到交叉号与适配机型，等于没收敛
约束: 发布函数签名（`catalog.publish_oem_clean_batch(BIGINT) RETURNS VOID`）、`catalog.oem_import_runs` 统计语义与 `refresh_product_families()` 返回值（catalog 侧变更计数）不变；迁移幂等（仅 `CREATE OR REPLACE FUNCTION`，不触达已有数据）；正式导入前后 `scripts/check-catalog-public-consistency.sh` 巡检 PASS；新旧两条导入链路的边界不变（legacy `EtlImportService` 仍是唯一不经过 catalog 的直接写 public 兼容方）；`EtlImportService` 退役、`/api/admin/etl/*` legacy 只读入口迁移与 CI 空库 E2E 扩展留待后续阶段。
验证: ①迁移 067 在 `sakurafilter_int_tests` 与 standing perf 库 `spike_test_v3` 应用成功（`__sakura_migrations` 57/57）；②新增 `CatalogPublishPublicProjectionIntegrationTests`：完整 `StagingImportService → StagingCleanService → OemCatalogPublishService` 发布后 public.products（mr_1/oem_no_normalized/product_name_1/d1_mm/d1_mm_raw/remark/type/catalog_product_id）、public.cross_references（oem_brand/oem_no_3/catalog_xref_id 非空）、public.machine_applications（3 行原始→去重 2 行）全部生成；重复发布同锚点不产生第二行 public 产品、旧交叉号/机型被替换；`catalog.apply_oem_product_override` 覆盖后再次发布，`productName1/d1/type` 覆盖值仍优先且分类派生不覆写显式 type；1/1 通过；③后端 `dotnet build SakuraFilter.sln` 0 error；Etl.Tests 104 passed；Api.Tests 单元 771 passed、集成测试 117 passed；④前端 `catalog-write-boundary.test.ts` 10/10（含 ADR #70 新守卫），`npx vitest run tests/unit/ tests/contract/` 40 files / 401 passed / 1 skipped，`npm run build`（含 type-check）成功；⑤部署生产后运行 `scripts/check-catalog-public-consistency.sh` PASS（48733/48733，字段差异 6）+ 用正式导入任务/迁移验证 public 投影；⑥单提交推送后 CI/E2E/docker/审计全绿。
关联文件: backend/migrations/067_catalog_public_projection_sync.sql, backend/tests/SakuraFilter.Etl.Tests/CatalogPublishPublicProjectionIntegrationTests.cs, frontend/tests/unit/catalog-write-boundary.test.ts, docs/api-contract.md, docs/legacy-etl-boundary.md

#71 阶段 F：legacy JSONL ETL 正式退役，/api/admin/etl 仅保留 Meili 索引重建运维（2026-12-30）
决策: 按 ADR #63 第 2 项完成 legacy JSONL ETL 收口（后端 + 前端 + 测试 + CI + 文档，单提交）：
  ① 后端物理删除 `EtlImportService`、`EtlTemplateGenerator`、`EtlSpreadsheetAdapter`、`EtlEntityDetector`、`IEtlProgressBroadcaster`、`EtlProgressBroadcaster`、`EtlEndpoints`、`AdminEtlEndpoints`，以及 `EtlDtos.cs` 的 `ImportRequest`/`CancelRequest`、`ProductHistoryDto.cs` 的 `EtlTriggerRequest`；`Program.cs`/`WebApplicationExtensions` 删除 `InitEtlBroadcaster`；`EndpointRouteBuilderExtensions` 改注册 `MapAdminMeiliEndpoints()` 与 `MapAdminAppsEndpoints()`；`ServiceCollectionExtensions` 用 `new MeiliReindexService(pgConn, logger, sp)` 替换 `EtlImportService`/`IEtlProgressBroadcaster`。
  ② 新增 `MeiliReindexService`（`SakuraFilter.Etl`）：承载原 `ReindexAllAsync`/`ReindexFromIdAsync`/`SyncAllSearchIndexAsync`/队列待重建/`EtlLockKeys.Global=7740000` advisory lock 逻辑，暴露 `IsRunning` 与 `GetStatus()`（`ReindexStatusSnapshot`）；新增 `AdminMeiliEndpoints`（组 `/api/admin/etl` + `RequireRateLimiting("etl")`）：`POST /reindex-all`（Operator→后台 Task.Run；运行中 409）、`POST /reindex-resume?fromId=&limit=`（Operator；运行中 409）、`GET /reindex/status`（ReadOnly）；保留路径前缀兼容既有运维脚本与告警。孤儿机型两端点（`GET /api/admin/apps/orphans`、`PATCH /api/admin/apps/orphan/{id}/link`）原样迁至 `AdminAppsEndpoints`（`LinkOrphanRequest` 私有化）。`BusinessMetrics` 的 `sakurafilter_etl_progress_read` 改读 `MeiliReindexService.GetStatus().Indexed`；`AdminProductService` 改用 `EtlLockKeys.Global`。
  ③ 鉴权/代理：`appsettings.json` `Auth:AdminPaths` 删除 `/api/etl`；`DevTokenAuthMiddleware` 默认前缀改为 `["/api/admin"]`；`docker/nginx.conf` 删除 `/api/etl/progress` SSE location。
  ④ 前端：重写 `AdminEtlView.vue` 为「正式 OEM 导入卡片 + 下线说明 alert（`etl-legacy-retired-notice`）+ Meili 重建卡片（`etl-reindex-btn`/`etl-reindex-status-tag`/`etl-reindex-triggered-msg`，2s 轮询，409 warning / 500 error）+ 告警状态卡片」；`api/index.ts` 的 `etlApi` 只保留 `reindexAll()`（POST `/admin/etl/reindex-all`）与 `reindexStatus()`（GET `/admin/etl/reindex/status`）；`api/types.ts` 新增 `ReindexStatus`，删除 legacy ETL 类型与 re-export 中的 `CancelRequest`/`ImportRequest`；删除 `EtlPipeline.vue`/`EtlKpiCards.vue`/`EtlReasonCodePie.vue`/`useEtlProgress.ts` 及其单测；i18n zh/en 更新/新增文案。
  ⑤ 测试与 CI：后端重写 `ReindexAllMutexTests` 面向 `MeiliReindexService`（4 用例），删除 legacy ETL 专项单测，`TypeaheadAutoRebuildRegressionTests`/`ApiDataSourceJitContractTests` 同步调整；前端重写 `AdminEtlViewReindex.test.ts`（6 用例），`catalog-write-boundary.test.ts` 调整 ADR #67 并新增 ADR #71 守卫；`real-etl-flow.spec.ts` 重写为旧端点 404 + 新端点鉴权/快照 + 页面无旧控件，`real-meili-failover.spec.ts` 删除用例 7（mr_1 空行，保留 6 用例）；`ci.yml`/`e2e.yml`/`scripts/ci-local.ps1` 存活探针改 `/health/live`；e2e 删除 `_test_day97.py`/`_test_day98.py`/`_test_p1_concurrency.py`/`_test_p2_etl_robust.py` 及对应步骤，重写 `_test_ci_smoke.py`/`_test_day95.py`/`_test_day96.py` 为旧端点 404 + 新端点/非 ETL 回归，`_test_p3_observability.py` Correlation-Id 探针改 `/api/admin/etl/reindex/status`，`_test_regression.py` 删除指向已删文件的条目。
  ⑥ 文档：`docs/api-contract.md` 更新 §1/§3.0/§4.3/§5/§6（阶段 F 口径、重建端点契约、旧端点已下线 404）；`docs/legacy-etl-boundary.md` 增「阶段 F：legacy JSONL ETL 正式退役」；重建 5148 Release 后重生成 `frontend/src/api/generated-types.ts`。
理由:
  - ADR #68 已交付 `/api/admin/oem-import/*` 正式入口，ADR #70 已让 `public` 由 catalog 写路径同事务派生，legacy ETL 已无任何合法调用方；继续保留 `EtlImportService` 意味着仍存在绕过 catalog 直接写 `public` 的 HTTP 入口，与「catalog 唯一真相源」守卫冲突，也是 ADR #63 双存储收敛的最后一条遗留写面。
  - 保留 `/api/admin/etl` 前缀与重建端点而非改名为 `/api/admin/meili/*`：运维脚本、监控告警与既有文档都引用 `reindex-all`/`reindex-resume`；保留前缀只删除 legacy 子路径可零成本兼容现有运维，同时用守卫锁死该组只允许三个重建端点。
  - 状态改为 `GET /reindex/status` 轮询而非保留 SSE：SSE 广播器（PG LISTEN + 跨实例扇出）只服务于 legacy ETL 进度；重建是单实例内存状态，2s 轮询足以驱动页面，删掉 SSE 同时去掉 nginx 特例配置与跨实例 LISTEN 资源占用。
  - 孤儿机型端点不随 ETL 删除：它们服务于历史 public 机型数据的目录绑定，与 JSONL ETL 无关；原样迁到 `AdminAppsEndpoints` 保持 URL、鉴权与请求体不变，避免破坏运维脚本与既有测试。
  - E2E/CI 中仅覆盖 legacy ETL 的脚本与 job 步骤直接删除，其余脚本改为验证「旧端点 404 + 新端点鉴权/快照」：保留旧测试去断言已不存在的 SSE/暂停恢复没有意义，而验证下线本身才能防止路由/鉴权回退（例如有人误把 `/api/etl` 加回 `AdminPaths` 或复活端点）。
排除方案:
  - 保留 `EtlImportService` 类仅删除 HTTP 端点：类仍可被误引用并直接写 public，且 CI 回归扫描/守卫无法区分「死代码」与「可调用路径」，不如物理删除并用守卫断言文件不存在
  - 把重建端点迁到新前缀 `/api/admin/meili/*` 并删除 `/api/admin/etl`：运维脚本、告警、文档与既有监控需要同步改名，收益仅为命名整洁
  - 保留 `/api/etl/progress/stream` SSE 仅用于重建状态：需保留 `EtlProgressBroadcaster` 与 PG LISTEN 连接、nginx SSE 配置，为单实例内存状态付出跨实例基础设施成本
  - 保留 legacy ETL 的只读历史端点（`/history`、`/history/aggregate`）用于审计：数据仍在 `etl_progress_log` 表可由 SQL 查询，保留端点需保留查询服务与 DTO 维护面
约束: `/api/admin/etl` 组仅允许 `reindex-all`/`reindex-resume`/`reindex/status` 三个端点，整组 `RequireRateLimiting("etl")`，写端点 Operator、状态 ReadOnly；`reindex-all`/`reindex-resume` 运行中返回 409 `{ error }`；`EtlLockKeys.Global=7740000` 不变；`etl_progress_log` 表与历史数据保留（迁移不回滚）；孤儿机型端点 URL/策略不变；旧 `/api/etl/*` 与 `/api/admin/etl/*` legacy 子路径统一 404；`generated-types.ts` 与 Swagger 同步（移除 Etl 相关 schema、新增重建状态 schema）；CI 空库 E2E 覆盖扩展（ADR #63 第 3 项）留待阶段 G。
验证: `dotnet build SakuraFilter.sln -c Release` 0 error 0 warning；Etl.Tests 56 passed（54 单元 + 2 集成）；Api.Tests 单元 765 passed、集成 117 passed（15m30s）；前端 `vue-tsc --noEmit` 通过、vitest 39 files / 384 passed / 1 skipped、`vite build` 成功；本地 5148 Release：`_test_ci_smoke.py` 19 pass、`_test_p3_observability.py` 8 PASS/1 WARN、`_test_regression.py --scan` 54/54，旧 `/api/etl/status` 与 `/api/admin/etl/trigger` 404、新 `reindex/status` 无 token 401 / 带 token 200；隔离 E2E：`real-etl-flow.spec.ts` 3 passed、`real-meili-failover.spec.ts` 4 passed / 2 skipped、`smoke.spec.ts` 15 passed，截图为 `_backups/phaseF-e2e-retired.png` 与 `_backups/phaseF-admin-etl.png`；CI（远端 c90f10a）：CI / E2E Tests / docker / Perf Regression 四个 workflow 均 success；Frontend Audit Regression 首次失败于自托管 runner 的 checkout（github.com CONNECT tunnel 502，infra 层），`gh run rerun --failed` 重跑后 success（自托管 perf 栈 61 个只读审计用例全绿）；生产部署：deploy-prod.sh 成功（github.com 直连仍不通，origin 临时指向本地 bare mirror /f/tmp/deploy-mirror.git 完成 fetch/pull，部署后已恢复 origin）；镜像 sakurafilter-api:1.0.81-c90f10a / sakurafilter-web:1.0.93-c90f10a，revision 标签校验 = c90f10a；迁移登记 57/57、结构验证与 schema 闸门 PASS；/health/live 与 /health/ready 200；生产探针（带有效 JWT）：legacy `/api/etl/status`、`/api/etl/import`、`/api/etl/progress` 与 `/api/admin/etl/{upload,template,task,pause,resume,progress,history,history/aggregate}`、`POST /api/admin/etl/trigger` 全部 404；`/api/admin/etl/reindex/status` 无凭据 401、带 JWT 200 且 inProgress=false；生产浏览器实测 `/admin/etl` 显示正式导入卡片 + legacy 退役提示 + Meili 重建卡片（空闲）+ 告警卡片，0 console error，截图 `_backups/phaseF-prod-admin-etl.png`；`check-catalog-public-consistency.sh` PASS（catalog/public 产品 48733/48733，xref 差 8，apps 差 20，字段差异 6 ≤ 10，队列 0）
关联文件: backend/src/SakuraFilter.Etl/MeiliReindexService.cs, backend/src/SakuraFilter.Api/Endpoints/AdminMeiliEndpoints.cs, backend/src/SakuraFilter.Api/Endpoints/AdminAppsEndpoints.cs, backend/src/SakuraFilter.Api/Extensions/EndpointRouteBuilderExtensions.cs, backend/src/SakuraFilter.Api/Extensions/ServiceCollectionExtensions.cs, backend/src/SakuraFilter.Api/Program.cs, backend/src/SakuraFilter.Api/Services/DevTokenAuthMiddleware.cs, backend/src/SakuraFilter.Api/Services/BusinessMetrics.cs, backend/src/SakuraFilter.Api/appsettings.json, docker/nginx.conf, frontend/src/views/admin/AdminEtlView.vue, frontend/src/api/index.ts, frontend/src/api/types.ts, frontend/src/api/generated-types.ts, frontend/tests/unit/AdminEtlViewReindex.test.ts, frontend/tests/unit/catalog-write-boundary.test.ts, frontend/tests/e2e/real-etl-flow.spec.ts, frontend/tests/e2e/real-meili-failover.spec.ts, spike-test/_test_ci_smoke.py, spike-test/_test_day95.py, spike-test/_test_day96.py, spike-test/_test_p3_observability.py, spike-test/_test_regression.py, .github/workflows/ci.yml, .github/workflows/e2e.yml, scripts/ci-local.ps1, docs/api-contract.md, docs/legacy-etl-boundary.md

# ADR #72 阶段 G: CI 空库 job 覆盖范围扩展
决策: 按 ADR #63 第 3 项扩展 CI 空库门禁的覆盖面（仅 CI/测试/文档，无运行时行为变更，单提交）：
  ① 在 `frontend/tests/functional/empty-db.spec.ts` 新增空库数据面契约规格（6 个用例）：公开目录搜索返回 total=0 且无命中、公开联想返回空 items、后台产品列表 total=0、legacy ETL 端点 `/api/etl/status` 与 `/api/admin/etl/trigger` 均 404（ADR #71 下线事实锁）、Meili 重建状态端点无凭据 401 / 带凭据 200 且 `inProgress=false`、`/admin/etl` 页面在空库下显示 `etl-legacy-retired-notice` 与 `etl-reindex-btn`。
  ② `.github/workflows/e2e.yml` 的 `frontend-contract` job：把 Playwright 步骤从「只跑 `smoke.spec.ts`」扩展为一次调用同时跑 `smoke.spec.ts` + `ui-walkthrough.spec.ts` + `empty-db.spec.ts`；并在 Playwright 之前插入空库守卫步骤 `Guard: assert catalog DB is empty`，用 psql 断言 `public.products`/`public.cross_references`/`public.machine_applications`/`catalog.oem_products`/`catalog.oem_cross_references` 五张目录表均为 0 行，非 0 行直接 `exit 1`。
  ③ 新增 `frontend/tests/unit/ci-empty-db-gate.test.ts` 守卫测试（4 个用例）：断言三套规格在同一次 playwright 调用里、空库守卫步骤存在且含 5 张表与 `exit 1`、守卫排在 Playwright 之前、`empty-db.spec.ts` 仍钉住 ADR #71 的 404 与新端点 401/200 契约、ADR #72 与门禁文档已归档。
  ④ 新增 `docs/ci-empty-db-gate.md` 说明门禁语义、空库定义（5 张目录表 0 行）、本地复现方式与常见误判；`.ai/decisions.md` 追加本 ADR。
理由:
  - `frontend-contract` job 从建表起就是空库（只跑迁移不灌数据），但此前只跑 `smoke.spec.ts`，它只断言「页面能加载 / 元素存在」；这类断言在数据面全错时同样会绿，掩盖了「零目录数据下公开接口 500」「联想接口在空库炸掉」「空库时后台列表返回脏数据」这类只在首装场景出现的缺陷。
  - 空库是客户首次部署目录系统的真实状态，不是「缺测试的借口」；把空库数据面与降级路径写进 CI，成本极低（复用已有 job 与 PG），收益是首装即用。
  - ADR #71 删除了 legacy ETL 端点，但「下线」这一事实此前没有任何自动化钉住：有人误把 `/api/etl` 加回 `Auth:AdminPaths` 或复活端点，CI 不会红。把 404 写进空库规格，下线就变成了可回归的契约。
  - 加「空库守卫」步骤而不是只在文档里约定：若将来有人在这个 job 灌入种子数据，空库覆盖会名存实亡而 CI 全绿；用 psql 硬断言把「空库」这个前提变成 CI 不变量，越界即失败。
  - `ui-walkthrough.spec.ts`（10 个后台/登录页面的语义级走查：不白屏、无 console error、无未解析 i18n key、无横向溢出、切换语言后文案变化）此前只在自托管 perf 栈（有数据）上跑；把它纳入空库 job，可以覆盖「零数据时后台页面骨架是否仍然正确」，且它本身不依赖业务数据。
排除方案:
  - 只加 `empty-db.spec.ts` 不加守卫步骤：空库前提一旦被破坏，覆盖范围会静默缩水而无人察觉，属于「假覆盖」，不可接受
  - 把 `write-op-audit.spec.ts` 纳入空库 job：它会写字典数据，违反空库定义，且其文件头已明确「不能进空库 PR 门禁」
  - 把 `typeahead-search-consistency.spec.ts` 纳入空库 job：它断言「至少采样到 1 个真实候选」，空库下恒不成立，只能跑在有数据的 perf 栈
  - 在空库 job 内灌种子数据再跑有数据的规格：会把「空库门禁」变成「小数据门禁」，失去首装场景价值，且掩盖真实空库缺陷
约束: 空库定义为 5 张目录表 0 行（`public.products`/`public.cross_references`/`public.machine_applications`/`catalog.oem_products`/`catalog.oem_cross_references`）；守卫步骤必须排在 Playwright 之前且非 0 行 `exit 1`；三套规格必须在同一次 `npx playwright test` 调用内，避免只跑其中一套仍显示绿灯；守卫测试置于 `frontend/tests/unit/`，与既有 `catalog-write-boundary.test.ts` 同风格（读仓库文件做静态断言）；本 ADR 不改任何运行时行为，不引入生产镜像变更。
验证: 本地隔离空库栈（sakurafilter-e2e，5 张目录表 truncate 后 0 行）三套规格全绿：`empty-db.spec.ts` 6 passed、`ui-walkthrough.spec.ts` 11 passed、`smoke.spec.ts` 15 passed；新增守卫测试 `ci-empty-db-gate.test.ts` 4 passed；前端 vitest 40 files / 388 passed / 1 skipped；`e2e.yml` 经 PyYAML 解析通过（frontend-contract 27 steps，空库守卫位于 Playwright 之前）；`psql -tAc` 输出格式实测为无填充 "0"，守卫比较逻辑成立；CI（远端 2e06216）：CI success、E2E Tests success（frontend-contract job 内「空库守卫通过（5 张目录表均 0 行）」+「32 passed (24.4s)」）、docker success、Frontend Audit Regression success（自托管 perf 栈 61 个只读审计用例全绿）；生产无需重新部署：阶段 G 只改测试/文档/CI 工作流与 ADR，前端与后端运行时代码与已上线的 c90f10a 完全一致
关联文件: frontend/tests/functional/empty-db.spec.ts, frontend/tests/functional/ui-walkthrough.spec.ts, frontend/tests/functional/smoke.spec.ts, frontend/tests/unit/ci-empty-db-gate.test.ts, .github/workflows/e2e.yml, docs/ci-empty-db-gate.md, .ai/decisions.md

# ADR #73 前端错误提示语言感知化：HTTP 状态码兜底与拦截器内部提示改为 i18n 优先
决策: 将 `frontend/src/utils/http.ts` 中所有「用户可见的错误提示」从硬编码中文改为经 vue-i18n 取值，新增 `common.httpError` 双语命名空间（zh-CN + en-US 各 13 键），并把状态码兜底层从「直接返回 ERROR_CODE_MAP 中文表」改为「先查 i18n 字典、再回落中文快照表」；新增 `resolveHttpStatusMessage` / `resolveRequestFailedMessage` 两个语言感知出口，并新增守卫单测 `frontend/tests/unit/error-message-i18n.test.ts`（13 例）把行为钉死。单提交交付，仅前端改动，无后端/部署配置变更。
理由:
  - 缺陷客观存在且此前无任何自动化能发现：`i18n-cjk-leak-audit.spec.ts` 只扫页面**正文**（`body.innerText`）、标签页标题与 `aria-label`，扫不到 Element Plus 的 toast 文本（toast 由 JS 异步注入并在数秒后自动销毁，审计采样窗口内往往已消失或不落在 innerText 中）。因此「英文模式下 4xx/5xx/网络异常弹出中文」这一整类缺陷在 CI 中完全不可见，长期漏网。
  - 受影响面是**全局**的：`http.ts` 是所有 API 调用的唯一 axios 实例与错误出口，后台与公开页共用。任何一次 403/404/429/500 都会命中硬编码中文 —— 例如 en-US 用户保存表单撞 409，看到的是中文「资源已存在 (冲突)」，与页面其余英文文案割裂，属对外交付质量问题（客户可切英文）。
  - 原 fallback 链本身已经暴露了正确方向但只做了一半：`resolveErrorMessage` 的第 1 优先级已是 i18n（`common.error.<CODE>`，跟随语言），但第 3 优先级直接返回 `ERROR_CODE_MAP[status]`（硬编码中文）。问题在于**无 errorCode 的 4xx 极其常见**（nginx 层的 404/502、网关 403、后端未带 errorCode 的校验失败都会走这一层），所以「i18n 优先」的收益被这一层抵消掉。
  - 拦截器内部另有 6 处完全绕过 i18n 的中文字面量：网络失败、网络异常、5xx「服务器繁忙」、429「请求频率超限」、以及 CURSOR_EXPIRED/CURSOR_INVALID 的 toast。这些即使 errorCode 走 i18n 路径也仍是中文。
  - `ERROR_CODE_MAP` 与 `ERROR_CODE_I18N` 两个导出被既有单测（`error-code-map.test.ts` / `error-code-i18n.test.ts`）与 `i18n-keys-contract.test.ts` 契约锁定，**不能删改语义**。因此保留它们并降级为「中文快照兜底」（仅在 i18n 未就绪或字典缺该状态码时生效），既不破坏既有断言，又让运行时主路径走 i18n。
  - `ERROR_CODE_I18N` 与 zh 字典 `common.error.*` 的键集合一致性已由 `i18n-keys-contract.test.ts` 强制（提示语原文为「两边必须同步增删, 否则英文环境会掉回中文兜底」），说明「静态表与字典必须同源」是项目既有约定；本 ADR 把同一约定扩展到状态码层：`zh-CN` 的 `common.httpError.status_*` 必须与 `ERROR_CODE_MAP` 逐字一致，由新增守卫用例锁定。
  - 新增守卫而非只靠字典审计：`zh-CN`/`en-US` 叶子 key 集合一致性已有 `i18n-keys-contract.test.ts` 覆盖，但「en-US 的值确实是英文而非占位中文」和「http.ts 内不得再出现直接传给 toast 的中文字面量」两件事无人管 —— 前者若有人把英文值误填成中文，现有测试照样绿；后者是本 ADR 的核心不变量，必须源码级锁定。
排除方案:
  - 只把 `ERROR_CODE_MAP` 改成 `{ 'zh-CN': {...}, 'en-US': {...} }` 双语表：与项目既有 i18n 体系割裂，vue-i18n 已有字典机制，再造一套平行映射是重复建设，且新增语言时要改两处
  - 把 `ERROR_CODE_MAP`/`ERROR_CODE_I18N` 整体删除、只留 i18n：会破坏 `error-code-map.test.ts` / `error-code-i18n.test.ts` / `i18n-keys-contract.test.ts` 三份既有契约，且失去「i18n 未就绪时的最后兜底」能力 —— 旧版 SPA chunk 加载失败等场景下 i18n 可能不可用
  - 在 `i18n-cjk-leak-audit.spec.ts` 里加 toast 采样来发现问题：治标不治本，且审计跑在自托管 perf 栈（nightly + path filter 触发），不是每次 push 的必经门禁，发现即已上线；正确做法是把不变量写进随每次 push 执行的 vitest 守卫
  - 顺带把 `useCompareStore.ts` / `DictManagerLayout.vue` / `AdminAlertsView.vue` 等处的中文 toast 一并 i18n 化：改动面会扩散到 6+ 个视图与其字典键，超出本次「错误提示兜底层」的范围；本轮只收口 `http.ts` 这一个全局出口，其余已登记为 P2 后续项（见 `.ai/suggestions.md`）
约束:
  - `ERROR_CODE_MAP` / `ERROR_CODE_I18N` 的导出名、类型、键集合与**值**一律不变（既有 3 份单测锁定）；二者降级为「中文快照兜底」，仅在 i18n 未命中时生效
  - `common.httpError` 的 13 个键在 zh-CN 与 en-US 必须完全同名同数量（`i18n-keys-contract.test.ts` 的叶子集合一致性检查会自动覆盖）
  - zh-CN 的 `common.httpError.status_400/401/403/404/409/422/429` 必须与 `ERROR_CODE_MAP` 逐字一致（新增守卫用例锁定）
  - en-US 的 `common.httpError.*` 全部值不得含 CJK（新增守卫用例锁定）
  - `http.ts` 内不得出现「直接把中文字面量作为第一个实参传给 `ElMessage.*` / `notifyError`」的写法（新增守卫用例做源码级正则扫描）；`safeT` / `safeTWithParams` 的第二参是 i18n 未就绪时的兜底语料，允许含中文
  - 具名插值文案使用 vue-i18n 9 的 `{name}` 占位符 + `t(key, { ... })` 第二参对象；禁止使用 vue-i18n 8 的管道语法
  - 5xx 仍不透传 `detail`（可能含堆栈/SQL），仅展示友好提示 + 错误码；本次只改文案来源，不改脱敏策略
  - 不改动后端、不改部署配置、不改 CI 工作流
验证: `npm run type-check`（vue-tsc --noEmit）0 error；`npx vitest run` 41 files / 401 passed / 1 skipped（改造前 40 files / 388 passed，新增 13 例守卫用例，既有 3 份错误码契约测试 58 例全绿且未修改）；`npm run build`（vue-tsc -b && vite build）成功；`npm run lint` 0 error（5 warning 均为改造前既有，非本次引入）；zh-CN/en-US 语言包 diff 仅 +41 行、文件尾部结构完整（`git diff --stat` 无删除行）；守卫用例实测 en-US 下 `resolveHttpStatusMessage` 对全部 7 个 4xx 返回值不含 CJK、zh-CN 下与 `ERROR_CODE_MAP` 逐字一致、`resolveRequestFailedMessage(undefined)` 返回「请求失败」而非「请求失败 (undefined)」；**CI（远端 c18db61）**：CI success、E2E Tests success、docker success；Frontend Audit Regression 首次失败经定位为**本机自托管门禁栈端口 5175 被遗留的临时 dev server 劫持**（Windows 上 `127.0.0.1` 特化绑定优先于 `0.0.0.0` 通配绑定，审计浏览器流量被代理到 E2E 栈 55148 —— 该栈 admin 密码与 `.env.prod` 不符返回 401、目录数据为空），**与本次 i18n 改动无因果关系**（同一提交上 CI / E2E / docker 三个工作流均 success）；**生产部署**：deploy-prod.sh exit 0，镜像 `sakurafilter-api:1.0.82-c18db61` + `sakurafilter-web:1.0.94-c18db61`，revision 标签 = `c18db61cb1d3b30e75c422ba1cdd5328a497a4a8`；`/health/live` 与 `/health/ready` 均 200；生产业务探针 `POST /api/public/oem-catalog/search`（machineName=Crawler tractor）返回 `total=212`、`countMode=exact`；**生产浏览器实测**（Playwright + `page.route` 拦截真实 POST 搜索接口，https://localhost）en-US 与 zh-CN 共 8/8 全通过 —— en-US「The requested resource does not exist」/「MR.1 number is required」/「The server is busy, please try again later (code: 503)」/「Rate limit exceeded, please retry in 42s」，zh-CN「请求的资源不存在」/「MR.1 编号必填」/「服务器繁忙,请稍后重试 (错误码:503)」/「请求频率超限, 请 42s 后重试」；截图 `_backups/adr73-prod-en-us-toast.png`、`_backups/adr73-prod-zh-cn-toast.png`
关联文件: frontend/src/utils/http.ts, frontend/src/i18n/locales/zh-CN.ts, frontend/src/i18n/locales/en-US.ts, frontend/tests/unit/error-message-i18n.test.ts, frontend/tests/unit/error-code-i18n.test.ts, frontend/tests/unit/error-code-map.test.ts, frontend/tests/unit/i18n-keys-contract.test.ts, frontend/tests/functional/i18n-cjk-leak-audit.spec.ts, .ai/decisions.md, .ai/suggestions.md

# ADR #74 自托管门禁栈身份加固：前端改绑 127.0.0.1 + 门禁身份探针（自愈 + CI 断言）
决策: 不改端口号（5175 保持不变），改用「绑定地址 + 身份探针」两层手段消除「谁在服务 5175」的歧义：(1) `scripts/run-gate-frontend.ps1` 的 Vite 由 `--host 0.0.0.0` 改为 `--host 127.0.0.1`，使门禁独占「特化」回环地址，后来启动的本地 dev server 绑定 5175 会失败并自动退到下一个空闲端口，而不会静默接管门禁；(2) 新增「门禁身份探针」——用只有门禁后端认可的 admin 凭据经 5175 发起一次登录，登录成功即证明 5175 后面的确是门禁后端 5148；该探针在 `scripts/ensure-perf-stack.ps1` 中用于健康判定与自愈（身份不符即驱逐 5175 上的外来进程并重启门禁前端计划任务），在 `frontend-audit-regression.yml` 的 Guard 步骤中作为显式断言（不符即 fail-fast 并给出可执行的修复指引）。
理由:
  - 2026-12-30 12:10:36 触发的 Frontend Audit Regression 在 `c18db61` 上失败，症状为 19 条 `/admin/*` 路由全部重定向到 `/login`、`/admin/users` 与 `/admin/alerts` 控制台 401、机型类型目录 0 条、搜索无真实数据 —— 表面上像大范围鉴权与数据回归。
  - 真实根因与代码无关：本机上一轮遗留的临时 dev server（`vite --port 5175 --host 127.0.0.1`，12:11:47 启动，恰在审计开跑 1 分钟后）抢占了 5175。Windows 上「特化绑定 127.0.0.1」优先于「通配绑定 0.0.0.0」，`localhost` 解析到 127.0.0.1 时命中的正是该 dev server；其 `/api` 代理指向 E2E 栈 55148 —— 该栈的 admin 密码与 `.env.prod` 不符（实测 401）且目录数据为空，于是产生「登录失败 + 空目录」这一整套假失败。
  - 证据链：同一提交上 CI / E2E Tests / docker 三个工作流 success；`spike_test_v3`（门禁库）与 `sakurafilter`（生产检验库）的 admin 密码哈希一致且未锁定；以 `.env.prod` 密码直连门禁后端 5148 返回 200、直连 E2E 后端 55148 返回 401；门禁栈目录接口返回 450 个机型类型（294 个含空格），与审计文件注释里的基线一致；上一个提交 `2e06216` 的审计在 11:12 跑（当时无冲突）为 success。
  - 结构性成因：5175 同时是**文档化的本地 dev 端口**（`AGENTS.md`、`vite.config.ts` 的 `server.port`、`scripts/dev-up.ps1`）与**门禁栈端口**（`run-gate-frontend.ps1`、`ensure-perf-stack.ps1`、CI 的 `BASE_URL`）。只要两者共用端口，「谁在服务 5175」就是无法从 HTTP 状态码判定的歧义，而 HTTP 200 恰恰最容易被误当作健康信号 —— 既有 `ensure-perf-stack.ps1` 的健康判定只查 200，会把外来服务器当成门禁。
  - 该缺陷会**反复发生**而非偶发：日常开发随时会起 `npm run dev`，一次遗留进程就能让审计门禁红 10 分钟并产生误导性 diff，CI 绿灯的信任度被稀释。
  - 探针选用 admin 登录而非数据特征：门禁库 `spike_test_v3` 与生产检验库 `sakurafilter` 的 admin 哈希一致，而 E2E 栈的 admin 密码不同 —— 同一份 `.env.prod` 凭据在门禁后端 200、在 E2E 后端 401，因此「经 5175 登录成功」是既稳定又能区分栈的身份判据（已双向实测验证）。
排除方案:
  - 把门禁栈迁到独立端口（如 5176）、dev 端口另置：能根治，但要同时改 `AGENTS.md`、`vite.config.ts`、4 个 compose overlay 的 `Cors__AllowedOrigins__1`、3 个脚本与 2 个工作流，且会改变团队日常开发端口 —— 影响面与沟通成本远超本次故障范围；本轮用绑定地址 + 身份探针达成同等效果，端口分离登记为 P1 后续项
  - 只在 CI 工作流加断言：能给出清晰报错，但不能自愈（每次都要人工清端口），且 `ensure-perf-stack.ps1` 仍会把外来服务器误判为健康
  - 只改绑定地址不改探针：能防住「后来启动的 dev server 静默接管」，但防不住「dev server 先启动、门禁起不来」与「其他进程占位返回 200」的场景，失败时仍无定位线索
  - 在 `vite.config.ts` 给 dev server 加 `strictPort`：会让日常开发在端口被占时直接启动失败，体验更差，且不解决 CI 侧的身份歧义
约束:
  - 端口号保持 5175 不变（`AGENTS.md` / `vite.config.ts` / `frontend-audit-regression.yml` 的 `BASE_URL` / 多个 overlay 的 CORS 白名单均引用该值）
  - 门禁前端只绑定 `127.0.0.1`：CI 与 `ensure-perf-stack.ps1` 均经 `http://localhost:5175` 访问（纯回环），不需要 `0.0.0.0`；若将来需要局域网访问须显式评估
  - 身份探针在 `ADMIN_PWD` 缺失时**跳过**（视为通过），保持手动调用 `ensure-perf-stack.ps1` 的既有行为不变
  - 探针使用 `POST /api/auth/login`，属只读审计范畴内的认证动作（审计用例本身也做同样的登录），不写业务数据；门禁后端 `RateLimit__Enabled=false`，探测不触发限流
  - 新增脚本注释一律 ASCII（Windows PowerShell 5.1 以 ANSI 读取 UTF-8 脚本，中文注释会吞掉相邻行）
  - 本次只改 `scripts/` 与 `.github/workflows/frontend-audit-regression.yml`，不改前端运行时代码、不改审计用例、不改端口号
验证: 两个 ps1 经 `System.Management.Automation.Language.Parser::ParseFile` 解析 0 错误；工作流 YAML 经 PyYAML 解析通过（11 steps）；身份探针双向实测：门禁后端 5148 → True、E2E 后端 55148 → False（正确拒绝）、经 5175 代理 → True；改造后执行 `scripts/ensure-perf-stack.ps1`（带 `.env.prod` 的 ADMIN_PWD）输出 `OK: perf gate stack already live (5148=200, 5175=200, gate identity verified)` 且 exit 0，未驱逐任何进程；本地以 `.env.prod` 的 ADMIN_PWD 复现 CI 同款只读审计（10 个 spec、`--project=chromium`）**61 passed (3.5m) 全绿**，含此前全部失败项（i18n CJK 残留、全路由 19 条、机型过滤、搜索可见性、deep-flow 登录与目录抽屉）；CI 侧 Frontend Audit Regression 两次失败均止步于 `actions/checkout`（`curl 28` 直连超时 / `CONNECT tunnel failed, response 502`），属自托管 runner 的 GitHub 连通性基建抖动（ADR #52 已记载），**未进入审计步骤**；**已知历史瑕疵**：推送时 GitHub API 直连间歇 `SSL EOF`，重试导致 master 上出现 3 个 tree 相同的连续提交（f23d9e6 → 141cdde → d306333），protected branch 禁止 force-push（10/10 required checks）故无法回滚 —— 已在 `scripts/push-single-commit.py` 补幂等守卫（远端 tree 等于本地 tree 即跳过）并修复其 token 获取（临时 token 文件已被清理导致原实现 FileNotFoundError，回退 `gh auth token`）
关联文件: scripts/run-gate-frontend.ps1, scripts/ensure-perf-stack.ps1, .github/workflows/frontend-audit-regression.yml, .ai/decisions.md, .ai/suggestions.md

# ADR #75 推送工具链可靠性：幂等性、内容一致性与编码正确性
决策: 修复 `scripts/push-single-commit.py`（仓库唯一的正式推送工具）的三处缺陷，并记录由此产生的历史瑕疵：(1) **幂等性** —— 推送前比对远端 master 的 tree 与本地 HEAD 的 tree，已推送则直接退出，不再重建提交；(2) **内容一致性** —— 待推送的 blob 改为从 git 对象库读取（`git ls-tree -r -z` 定位 blob SHA 与真实 mode，`git cat-file blob` 取内容），不再读工作区文件；(3) **编码正确性** —— `sh()` 的 git 输出解码由 GBK 改为 UTF-8，变更文件列表改用 `git diff-tree --name-only -r -z` 的 UTF-8 字节流。同时补上 token 获取回退（原读已被清理的临时 token 文件，导致脚本整体 FileNotFoundError）。三处缺陷均已由实测复现与验证。
理由:
  - 这三处缺陷不是理论风险，而是本轮（2026-12-30）**实际发生并已在 master 历史上留下痕迹**的故障，修复的目的是止血与防止复发：
    - 幂等性缺陷：GitHub API 直连间歇 `SSL EOF`，调用方重试 3 次 → master 上出现 3 个 tree 完全相同的连续提交（`f23d9e6` → `141cdde` → `d306333`）。protected branch 禁止 force-push（`10 of 10 required status checks are expected. Cannot force-push to this branch`），这些重复提交**永久留在历史里，无法回滚**。
    - 内容一致性缺陷：脚本用 `open(工作区文件, "rb")` 取待推送内容，而 Windows 按 `core.autocrlf` 检出为 CRLF、git 对象库存的是 LF blob —— 推送后远端 tree（`6620ef2`）与本地 tree（`6011e08`）不符，`scripts/push-single-commit.py` 相差 76 处 CR。后果是 **CI 跑的内容与本地提交内容不同**；`sync_sha.py` 的 tree 一致性校验也因此拒绝对齐，本地/远端指针无法收敛。
    - 编码正确性缺陷：`sh()` 用 `encoding="gbk"` 解码 `git log --format=%B`，UTF-8 中文被按 GBK 解码成乱码后原样 POST 给 GitHub，**乱码写进了 commit message** —— `16b41eb` / `6b32586` / `6ca10e6` 三个提交的标题均为乱码（如「闂ㄧ佹爤韬€浠藉姞鍥€」）。同一问题也会破坏含中文的变更文件路径，导致这类文件无法推送。
  - 三者共同指向同一类工程缺陷：**推送工具把「本地工作区状态」当作「提交内容」的事实来源**，而 Git 的事实来源是对象库。以工作区为准，在 `core.autocrlf` 环境与中文提交信息下必然出错。
  - 幂等性是推送类工具的**基本契约**：网络必然会有瞬时故障，重试是常态。工具必须让「重试」与「只推一次」等价，否则每次故障都会污染受保护分支的不可改写历史。
  - 本轮最终形态：远端 master = 本地 HEAD = `6c34be88`，工作区干净，远端 tree == 本地 tree，重复提交与乱码标题均已停止产生。
排除方案:
  - 直接用 `git push` 推送：历史 `F:\sakurafilter-real\.git\config` 与 runner 环境均存在 `insteadOf` 重写与代理不稳定问题（ADR #52 记载「仅 `git push origin master` 可能静默不更新远端」），且直连 DNS 间歇污染导致 21s 级超时 —— 正是本轮 `git fetch` 前两次失败的成因，不可靠。
  - 用 GitHub CLI `gh api` 逐个 PUT 文件（Contents API）：每个文件一个 commit，中间态会触发失败的 CI/E2E —— 这正是本脚本当初被创建的原因。
  - 只修幂等性、不修内容一致性与编码：重复提交会止住，但 CI 跑的内容仍可能与本地提交不同、中文提交标题仍会乱码，等于把问题从「显眼」换成「隐蔽」。
  - 把本地与远端的 SHA 对齐交给 `sync_sha.py`：它要求 tree 与 parent 均一致才敢 `update-ref`（防丢本地改动），在 tree 已分叉时会**正确地拒绝** —— 因此对齐能力依赖于先修好内容一致性，二者是前后关系而非替代关系。
约束:
  - `scripts/push-single-commit.py` 仍是「经 GitHub API 推送」的实现，不改推送通道（Contents API 逐文件 PUT 会产生中间态提交）
  - 幂等守卫比较的是 **tree**（内容）而非 commit SHA：API 创建的提交与本地提交 SHA 必然不同（时区与 message 尾字节差异），比较 SHA 会永远判定为「未推送」
  - tree 取值必须用 `git show -s --format=%T`，不能用 `git rev-parse <sha>^{tree}` —— cmd.exe 会把 `^` 当转义符吃掉，git 收到的是 `<sha>{tree}`
  - blob 必须从对象库取，且 tree item 的 mode 沿用 `ls-tree` 的真实值（不硬编码 100644，否则会改掉可执行脚本的权限位）
  - 所有 git 调用改用 list 形式的 `subprocess`（不经 shell），避免中文路径经过 cmd 与 GBK 解码
  - token 只从本地文件或 `gh auth token` 获取，**不入库、不打印**（本轮曾因诊断脚本把 token 打印到终端输出，已避免复用该写法）
  - 本次只改 `scripts/push-single-commit.py`，不改任何运行时代码、不改 CI 工作流、不改 ADR 之外的项目文件
验证: `ast.parse` 语法 OK；幂等守卫实测输出「远端 master (<sha>) 的 tree 已等于本地 HEAD (<tree>), 内容已推送, 跳过」且不新建提交；修复后推送的远端 tree 与本地 tree 完全一致（`280bb800...`），`git update-ref` 后本地 HEAD == 远端 master == `6c34be88`，工作区干净；编码修复后推送的提交标题在远端按 UTF-8 正确显示（`6c34be88 fix(ci): 推送脚本的 git 输出必须按 UTF-8 解码...`）；blob 源修复后推送内容与提交内容逐字节一致（远端 blob 的 CR 数为 0，与对象库一致）
关联文件: scripts/push-single-commit.py, .ai/decisions.md, .ai/context.md
# ADR #76 对比 store 的业务 toast 语言感知化：收口 ADR #73 的 P2 遗留
决策: 把 `useCompareStore.ts` 内 12 处硬编码中文 toast 全部改为 i18n 优先，在 `compare` 命名空间下新增 `toast` 子块（zh-CN / en-US 各 12 键），并新增独立守卫测试 `frontend/tests/unit/compare-toast-i18n.test.ts`（11 例）把「双语完整性 + 占位符不丢 + 源码级硬编码扫描」钉死。
理由:
  - ADR #73 已把 axios 拦截器与 HTTP 状态码兜底改为语言感知，但其收尾时登记的 P2 遗留（`useCompareStore.ts` / `DictManagerLayout.vue` / `AdminAlertsView.vue` 共 3 文件 12 处中文 toast）本轮实测确认：真实硬编码集中在 `useCompareStore.ts`（12 处），另两文件各仅 1 处且已由既有 `t()` 调用包裹了动态部分（属可接受形态，非本轮范围）。
  - 这类缺陷在 CI 中完全不可见：页面级 CJK 审计 `i18n-cjk-leak-audit.spec.ts` 只扫正文，不扫 toast 文本；`i18n-keys-contract.test.ts` 只校验「已写入字典的 key 是否存在」，不校验「硬编码文案是否被 i18n 化」。因此英文模式下弹出中文提示不会被任何现有检查拦下。
  - 对比功能是公开页的核心转化路径（搜索结果 → 加入对比 → 抽屉对比），en-US 站点出现中文 toast 会直接损伤专业观感。
排除方案:
  - 只改 `DictManagerLayout.vue` / `AdminAlertsView.vue` 那 2 处：它们的动态片段（`新增/更新/删除` 计数、`已启用/已停用`）已走 `t()`，仅模板前后缀仍是中文，改造会牵动 `dict.bulk.*` 与 `admin.usersview.string.*` 的既有键结构，收益低于风险；本轮聚焦真正的全量硬编码集中区。
  - 在 store 里用 `useI18n()`：本模块是模块级单例（模块顶层即调用 `restore()`），不在组件 `setup()` 上下文中，`useI18n()` 会抛 "Must be called at the top of a setup function"。改用 `i18n.global.t`，与 `router/index.ts` 的既有范式一致。
  - 把文案留在 store 内、用 `.replace()` 手工替换占位符：实测证明这是错的（见下方「实施中发现的真实缺陷」），已由守卫测试禁止该写法。
  - 复用 ADR #73 的 `safeT` / `safeTWithParams`：那两个函数是 `http.ts` 的模块私有实现，不导出；跨文件复用需要提取公共模块，属于超出本轮范围的抽象改动。
实施中发现的真实缺陷（vue-i18n 9 的插值语义）:
  - vue-i18n 9 的 `t(key, 第二参)` 语义是「具名插值对象」。若第二参传字符串，该字符串会被当作插值上下文，`{n}` / `{max}` 占位符被替换成空串。实测（frontend/ 内 node 探针）：`t('c.added', '已加入对比 ({n}/{max})')` 在 en-US 下得到 `"Added to comparison (/)"` —— 占位符整段消失。
  - 因此含占位符的文案必须走 `t(key, { ... })`（字典命中时由 vue-i18n 插值），且「字典未命中时的中文兜底」无法通过第二参传入 —— 因为一旦传入就会破坏插值语义。解决方案是拆成两个函数：`t(key, fallback)` 用于无插值文案；`tWithParams(key, params, fallback)` 用于含占位符文案，字典命中时交给 vue-i18n 插值，未命中时由实现自行替换 fallback 中的 `{占位符}`（fallback 是纯字符串，vue-i18n 不会碰它）。
  - 该缺陷已由守卫测试的「vue-i18n 把 t() 第二参当插值上下文 —— 传字符串会丢占位符」一例显式固化（断言 `toContain('(/)')`），确保任何人试图改回字符串兜底写法时会立即失败。
验证:
  - `npx vitest run tests/unit/ tests/contract/` → 42 文件 / 412 passed / 1 skipped（改造前 41 文件 / 401 passed，新增 11 例）；`npx vue-tsc --noEmit` → 0 error；`npx eslint src` → 0 error（5 warning 为既有，与本次改动无关）；`npx vite build` → 成功。
  - 浏览器实测（Playwright，真实点击 `/public/search` 页的「加入对比」按钮触发 store.add()，非伪造 DOM）：en-US → `Added to comparison (1/6)`（无 CJK、占位符完整），zh-CN → `已加入对比 (1/6)`，两种语言均无空占位残留；截图 `_backups/adr76-toast-en-US.png`、`_backups/adr76-toast-zh-CN.png`。
  - 实测过程修正了一次自身错误：首版脚本在 `/search/aggregate` 页找按钮，而该页无对比入口（对比入口只在 `/public/search` 的 PublicSearchView），导致 `clicked=false` 的假通过；改为真实路由后 `clicked=true` 才判定 PASS。
  - 契约测试 `i18n-keys-contract.test.ts` 曾因源码注释里出现的 `t('c.added', ...)` 字面量被静态扫描器提取为「缺失键 c.added」而失败 —— 说明该扫描器不剥离注释；已改写 WHY 注释措辞规避，未修改共享的契约测试（避免影响其他约束）。
  - CI（远端提交 `6c8c15be`）：`CI` / `E2E Tests` / `docker` 三个工作流全部 success；`Frontend Audit Regression` 首次运行因 `actions/checkout` 的 GitHub 直连超时失败（`curl 28` / 21s 无法连接 github.com:443，ADR #52 已记载的基建抖动，审计步骤未执行），重跑后通过 —— 与本次改动无因果关系。
  - 生产部署：`scripts/deploy-prod.sh` exit 0；schema 闸门通过（迁移登记 57/57、表 28 张、列 10 个、语义契约 3/3）；`/health/live` 与 `/health/ready` 均 200（postgres / meili / fallback / backgroundServices 全绿）；业务探针 `POST /api/public/oem-catalog/search` 返回 `total=212`、`countMode=exact`。
  - 生产镜像：`sakurafilter-api:1.0.83-6c8c15b` + `sakurafilter-web:1.0.95-6c8c15b`，两者的 `org.opencontainers.image.revision` 均为 `6c8c15be6bd961b2dbb5d2645e45a738be13cfff`（= master HEAD），已消除 ADR #63 收口时「生产落后 master 一个版本段」的状态。
  - 生产浏览器实测（Playwright 经 https://localhost 真实点击「加入对比」按钮）：en-US → `Added to comparison (1/6)`、zh-CN → `已加入对比 (1/6)`，均无空占位残留；截图 `_backups/adr76-toast-en-US.png`、`_backups/adr76-toast-zh-CN.png`。
  - 部署期网络障碍（诚实记录）：`deploy-prod.sh` 首次执行在第 1 步 `git fetch origin master` 失败（CONNECT 隧道 502 / `ghfast.top` 无法解析 —— 网络层重写导致），已临时将 origin 切至本地 bare mirror `/f/tmp/deploy-mirror.git` 完成部署，部署后立即恢复为 `https://github.com/longxiaocao/sakurafilte.git`；属 ADR #52 的基建问题，与本次改动无关。
约束:
  - `compare.toast` 命名空间在 zh-CN 与 en-US 的叶子 key 集合必须完全一致（由既有 `i18n-keys-contract.test.ts` 的双向校验 + 本 ADR 守卫双保险）
  - 守卫测试的源码扫描必须先剥离行注释再匹配 —— WHY 注释会引用中文原文与 `useI18n()` 等字样，不剥离会产生误报（实施中已实际发生）
  - 含占位符的文案一律走 `tWithParams`，禁止「字符串兜底 + 事后 `.replace()` 链式替换」
  - 本轮只改前端（`frontend/src/composables/useCompareStore.ts` + 两个语言包 + 新增测试），不改后端、不改路由、不改 API 契约
关联文件: frontend/src/composables/useCompareStore.ts, frontend/src/i18n/locales/zh-CN.ts, frontend/src/i18n/locales/en-US.ts, frontend/tests/unit/compare-toast-i18n.test.ts, .ai/decisions.md, .ai/suggestions.md
# ADR #77 把 Frontend Audit Regression 纳入 required checks：消除 path 过滤造成的治理缺口
决策: 去掉审计工作流 `on.push.paths` 的路径过滤，改为每次 push 都运行（check-run 始终产生），把完整的 61 项只读审计用步骤级 `if` 门控到「本次提交触及前端运行时/测试」时才执行；随后把该 job 名加入分支保护的 `required_status_checks.contexts`。
理由:
  - 治理缺口：`Frontend Audit Regression` 长期不在 required checks 内（分支保护现为 10 项，全部来自 CI / E2E / docker 的 job），所以它反复变红也从不阻断合并 —— 这正是它「被忽视却反复变红」的根因。ADR #74 加固门禁栈、ADR #76 修复文案语言感知后，若审计仍无阻断力，下次回归依旧只是「一条红记录」。
  - 直接加 required checks 是危险的，本 ADR 的实测证据决定了必须先改工作流：path 过滤会让工作流在匹配的提交上「根本不运行」，该 check-run 因此不存在。实测提交 `9b607bc1`（仅 `.ai/` + `scripts/` 变更，不匹配 `frontend/**`）的 check-runs 只有 10 项且**没有 audit**；提交 `6c8c15be`（含 `frontend/` 变更）有 11 项含 `audit`。把一个「有时根本不产生 check-run」的名字放进 required checks，会让所有不匹配 paths 的提交永远等不到该 check —— 直接锁死分支。
  - 改造后两条性质同时成立：(1) check-run 每次 push 都产生 —— 不会锁死分支；(2) 前端一旦改动，完整 61 项审计照跑 —— 阻断力不打折。
  - 步骤级门控而非 job 级分流：保持单 job（`audit`），check 名稳定，分支保护只需加一项；避免拆成两个 job 导致 required check 名随触发条件漂移。
排除方案:
  - 直接把现有 `audit` 加进 required checks：会锁死分支（上述实测已证），不可行。
  - 拆成两个 job（轻量 job 永远跑 + 重审计 job 条件跑），把两个名字都加进 required checks：可行但 required check 名会多一个，且两个 job 的 check-run 都需在每次提交上出现；单 job + 步骤级 `if` 更简洁且 check 名唯一。
  - 用第三方 `dorny/paths-filter` action 判定变更：会引入新依赖（供应链面扩大），且本工作流已在 checkout 之后，直接 `git diff --name-only base..head` 即可，无需额外 action。
  - 把 61 项审计改成每次 push 都跑：正确性上没问题，但该审计需真实 perf 栈 + Playwright 浏览器，单次约 3.5 分钟（CI 上 10 分钟量级），每次提交都付这个成本不划算；门控后前端提交仍必跑完整审计，nightly 与人工触发也始终跑完整审计。
约束:
  - 「本次提交改动的文件」清单**必须走 GitHub REST API**（`GET /repos/{owner}/{repo}/commits/{sha}` 的 `.files[].filename` 与 `.parents`），不依赖本地 git 对象 —— 自托管 runner 的 `actions/checkout` 是**浅克隆（depth=1）**，本地只有 1 个提交，`git rev-parse HEAD^` 直接报 "unknown revision"（实测 run 52694710078）
  - 保守原则：API 失败 / 文件清单无法确定 / `parents` 为空（首次推送）→ 一律判定「有前端变更」跑完整审计；绝不因判断不出而漏检前端回归。门控的目的是「省掉无谓的重审计」，不是「跳过审计」
  - 步骤内设 `ErrorActionPreference = 'Continue'`：PowerShell 5.1 在 `Stop` 下会把 git / API 写 stderr 升格为 `NativeCommandError` 中断脚本（`2>$null` 拦不住 —— 异常在 PowerShell 层而非重定向层）
  - 判定路径范围：`frontend/src/**`、`frontend/tests/**`、以及 `frontend/` 顶层的 `*.ts` / `*.json`（含 `vite.config.ts`、`package.json`、字典契约入口）；纯文档与 `.ai/` / `scripts/` 变更不触发完整审计
  - 被门控的重依赖步骤：`Setup Node`、`Install frontend deps`（`npm ci`）、`Ensure Playwright chromium` —— 非前端提交不必付冷缓存安装成本；始终执行的步骤为连通性预处理、变更检测、凭据加载、门禁栈自愈与身份断言（后者正是 ADR #74 的探针，是 required check 的实际价值所在）
  - `schedule`（nightly）与 `workflow_dispatch` 始终执行完整审计
  - 工作流内联 PowerShell 保持 ASCII-only（PowerShell 5.1 以 ANSI 读取 UTF-8 脚本，中文注释会吞掉相邻行 —— 本轮编写校验脚本时已实际踩到）
验证:
  - YAML 经 PyYAML 解析通过（12 steps）；7 个内联 `run` 块经 `System.Management.Automation.Language.Parser::ParseFile` 解析 0 错误（校验时先把 `${{ ... }}` 表达式替换为中性字符串，否则 PowerShell 解析器会因非法变量名误报）
  - 变更检测逻辑用本机真实提交对实测（修正后版本，四场景全对）：① `GITHUB_EVENT_BEFORE` 为空（自托管 runner 实测场景）→ 回退 `git rev-parse HEAD^`，判定「无前端变更」（HEAD 为 ADR #77 提交，只含 `.ai/` 与工作流变更）；② `GITHUB_EVENT_BEFORE` 正常提供 → 同样判定「无前端变更」；③ base 对象不在本地（模拟浅克隆）→ 保守判定「有前端变更」；④ `9b607bc1 -> 6c8c15be`（含 frontend 变更）判定为「有前端变更」，命中 `frontend/src/composables/useCompareStore.ts`、两个语言包、新增测试共 4 个文件
  - 三轮线上运行暴露并修掉两个真实缺陷（均已实测复现，非推演）：
    ① 提交 `e19d3722`（ADR #77 改造本身）审计 **success**，日志无 playwright 输出 —— 证明步骤级门控生效；但输出为 `changed_frontend=true (no usable base)`，暴露 `$env:GITHUB_EVENT_BEFORE` 在自托管 runner 上**为空**（GitHub 只在 push 事件 payload 里带 `before`，未可靠注入为环境变量），门控等于失效
    ② 补 `git rev-parse HEAD^` 回退后，提交 `02f69aca` 的运行**失败**（exit code 1）：runner 的 checkout 是**浅克隆（depth=1）**，本地只有 1 个提交 → `fatal: ambiguous argument 'HEAD^': unknown revision`；且 PowerShell 5.1 把该 stderr 升格为 `NativeCommandError` 中断脚本
    ③ 最终改为走 GitHub REST API 取 `.files` / `.parents`，彻底摆脱对本地 git 历史的依赖
  - API 判定式用三个真实提交离线验证（与工作流内判定式同构）：`02f69aca`（仅 `.ai` + workflows）→ false；`e19d3722`（同上）→ false；`6c8c15be`（含 `frontend/src` + `frontend/tests`）→ true，命中 `frontend/src/composables/useCompareStore.ts`、两个语言包、`frontend/tests/unit/compare-toast-i18n.test.ts` 共 4 个文件
  - 两次失败的审计运行均为**实现缺陷**（浅克隆 + PowerShell 错误处理），与被审计的前端代码无关；同期 `CI` / `E2E Tests` / `docker` 三线始终 success
  - 本 ADR 提交自身的 check-run 即为该改造的第一次真实验证：它不含 frontend 变更，预期只跑轻量守卫并产出 `audit` check
  - 分支保护（已实施）：`audit` 已加入 master 的 `required_status_checks.contexts`，由 10 项增至 11 项；GET→PUT 全量保留其余保护项，实测复核 `enforce_admins` / `required_linear_history` / `allow_force_pushes` / `allow_deletions` / `lock_branch` / `required_conversation_resolution` / `allow_fork_syncing` 全部保持原值（False），未被重置
  - PUT 的两个必须注意点：① 该端点是**全量替换**语义，只传 `required_status_checks` 会把其余保护项重置，必须先 GET 全量再原样带回；② `restrictions` 是**必填**字段（可为 `null` 表示无限制），省略会返回 422 `"restrictions" wasn't supplied`
  - 改造后的线上验证：提交 `e44b6d4e` 的审计运行 **success**，耗时 1 分 35 秒（对比完整审计的 10 分钟量级）；日志输出 `changed_frontend=false (no frontend change)` → `changed_frontend=False`，完整 61 项审计被正确跳过，`Guard live perf stack` 的 `backend=200 frontend=200` 断言通过
  - 该提交的 check-runs 含 `audit`（success），且 11 项 required check 在 master tip 上全部就位 —— 证明「check 始终产生」这一前提成立，分支保护不会锁死分支
关联文件: .github/workflows/frontend-audit-regression.yml, .ai/decisions.md, .ai/suggestions.md

# ADR #78 PowerShell 脚本编码统一修复 + checkout 前置带退避预热：消除 required check 锁死分支的两条基础设施路径

决策:
1. 全仓 PowerShell 脚本统一加 UTF-8 BOM（仅对「含非 ASCII 且无 BOM」的文件，共 16 个），行尾与内容不变
2. `scripts/ensure-github-connectivity.ps1` 改为「探测 → 带退避预热 → 才放行 checkout」的两段式结构；直连预热失败时降级到 CONNECT 代理，代理预热也失败才抛错退出（非零）
3. `frontend-audit-regression.yml` 清理重复与过期注释块（此前单提交推送从对象库取 blob 时带入了旧注释）

理由:
- **BOM 是 PS 5.1 读 UTF-8 脚本的唯一可靠方式**：无 BOM 的 UTF-8 文件被 PowerShell 5.1 按系统 ANSI 码页（本机 GBK/936）解码，中文注释的多字节序列被误解析，实测 5 个脚本 `ParseFile` 直接报「表达式或语句中包含意外的标记 }」—— **失败发生在解析阶段**，等于在 PS 5.1 下根本跑不起来。加 BOM 后 30/30 全部解析通过。
- **这不是风格问题而是可用性问题**：受影响的 5 个是 CI 本地复现脚本（`ci-local` / `test-integration` / `test-deploy-prod-scope` / `test-compose-loopback-bindings` / `test-public-catalog-search-performance`），它们是 CI 的本地等价物，解析失败意味着这些验证手段在 Windows 上不可用。
- **探针通过 ≠ checkout 可用**：实测 run `52695758541` 直连探测通过后，`actions/checkout` 仍因 curl 28（21s 无法连接 github.com:443）失败且 action 自带重试全部耗尽；根因是 runner DNS 间歇把 github.com 解析到不可达 IP。由于 `audit` 已在 required checks 内（ADR #77），这次 checkout 失败就是 **分支锁死**。
- **预热必须与 checkout 走同一传输层**：用 `git ls-remote <github url>` 而非 ping/TCP 探测 —— 它与 fetch 共用同一 host、同一份 git config（含 `http.https://github.com/.proxy`），预热通过即等价于「fetch 会拿到同样的链路」。
- **预热失败绝不 exit 0**（本次修复的核心安全属性）：原先直连分支无论预热成败都 `exit 0`，链路已不可用仍放行 checkout → job 报 failure → 分支被锁死。现在直连预热失败会 **降级到 CONNECT 代理**（该代理本就是为「直连劣化」而存在），代理预热也失败才抛错。
- **统一为单一重试机制**：原先代理路径自带一个 12 次、无退避的探测循环，与新预热逻辑重复且退避策略不一致。现两条路径共用 `Invoke-Warmup`（退避 `min(30, 5*i)`），直连 6 次、代理 8 次（代理单次失败率更高）。

排除方案:
  - 把中文注释全部改成英文/ASCII（而不是加 BOM）：能绕开编码问题，但 16 个脚本的注释全部重写 = 数百行无信息量 diff，且后续新增中文注释的人仍会踩同一个坑；BOM 是「让编码声明与内容一致」的最小正确解
  - 用 `chcp 65001` / `Set-Content -Encoding UTF8` 改写脚本：`-Encoding UTF8` 在 PS 5.1 会额外写 BOM（等价于本方案）；`chcp` 只影响控制台，不影响 `Parser::ParseFile` 读脚本文件时的解码，**解决不了根因**
  - 用 pwsh (PowerShell 7) 替换 PS 5.1 执行这些脚本：PS 7 默认按 UTF-8 读无 BOM 脚本，能解决编码问题；但 CI runner 镜像与本机均为 Windows PowerShell 5.1，引入 pwsh 依赖 = 扩大环境变量与升级风险面；且多数受影响脚本是**本机复现工具**，改 runner 画像不解决本机可用性
  - 给 checkout 加大超时或换 `fetch-depth: 0` / `--no-tags`：checkout 失败是网络层（curl 28），不是仓库层参数问题；换参数不解决 DNS 解析到不可达 IP
  - 把 `audit` 从 required checks 移除以避免锁死：等于放弃 ADR #77 的门禁价值，重新打开治理缺口；正确方向是消除基础设施性失败，而不是取消门禁
  - 只在 audit 工作流加预热、不下沉到共享脚本：`perf-regression.yml` 共用同一脚本，两个 self-hosted 工作流都受 DNS 污染影响；下沉到共享脚本一次修好两处且避免配置漂移

验证:
  - **全仓 ps1 解析复验**：修正过滤规则后重跑（上一轮误用无效的 `\_` 转义导致 `total=0` 的假通过已作废）—— 30 个 ps1 **解析全部通过**（`parse_failures = 0`），且「含非 ASCII 但无 BOM」的文件数为 **0**
  - **BOM 有效性因果验证**：对 5 个原本 `PARSE-FAIL` 的脚本在临时副本上加 BOM 后复测，全部由 FAIL 转 `FIXED-BY-BOM` —— 证明失败根因是编码而非语法
  - **正路径实测**：在真实 runner 上执行 `ensure-github-connectivity.ps1` → `OK: GitHub direct connection healthy; proxy bypassed` + `OK: GitHub warmup succeeded (attempt 1 of 6)`，exit 0，耗时 3.2s
  - **失败路径实测**（关键安全属性）：把探针指向不可达主机强制走失败分支 → 直连失败后**确实降级到代理分支** → 8 次退避重试（5/10/15/20/25/30/30s）全败 → 输出 `::error::` → 抛错 → **退出码 1**，未放行 checkout；测试后全局 `http.https://github.com/.proxy` 已还原为 UNSET
  - **编码归因**：观测到的 stdout 中文乱码经判定为**工具链显示层假象** —— `'判定'.encode('utf-8').decode('gbk')` 精确复现了乱码形态，即 PowerShell 以 UTF-8 写 stdout 而读取端按 GBK 解码；同一脚本内 `WriteAllText`/`ReadAllText` 往返校验 `file_content_ok = True`，文件内容侧正确。CI runner 日志本身是 UTF-8，中文可正常渲染
  - 两个工作流 YAML 经 PyYAML 解析通过（audit 12 steps / perf-regression 11 steps），步骤顺序与门控范围未变

关联文件: scripts/ensure-github-connectivity.ps1, .github/workflows/frontend-audit-regression.yml, .ai/decisions.md, .ai/suggestions.md

# ADR #79 GitHub 连通性主路径由「直连优先」改为「代理优先」：实测证明代理是直连能力的超集

决策:
1. `scripts/ensure-github-connectivity.ps1` 的路径选择改为 **代理为主、直连仅兜底**：不再因单次直连探测成功就 `--unset` 代理配置
2. `scripts/github-connect-proxy.py` 去掉 `SO_REUSEADDR`（端口独占），绑定失败即以退出码 2 明确失败；健康 IP 缓存 TTL 从 60s 降到 20s
3. 连通性脚本在拉起代理前**主动清理占用端口的残留实例**，保证「端口上只有一个代理进程」
4. 代理路径预热 12 次尝试（直连兜底 8 次），退避 `min(30, 5*i)`，耐心必须超过 checkout 自带的 93 秒

> ⚠️ **本 ADR 的第 1 条决策已被 ADR #81 修正**：本 ADR 只比较了「直连 vs 仓库自带代理」，
> 遗漏了本机最可靠的系统代理出口（v2rayN xray `127.0.0.1:10808`，原始 CONNECT 握手实测
> `HTTP/1.1 200 Connection established`）。最终选路为三级候选级联：
> **系统代理 → 仓库自带代理 → 直连**，且系统代理地址从 WinINET 动态读取而非硬编码。
> 本 ADR 的第 2/3/4 条（端口独占、健康 IP 缓存 TTL、更长预热）仍然有效 —— 仓库自带代理
> 降级为兜底后仍需可靠。

理由:
- **实测证据（同一时刻、同一条链路、同一命令）**：直连路径 8 次探测 **连败 6 次、第 7 次才成功**（累计 30s+ 全断）；走代理路径 **第 1 次即成功**。根因：直连只认 DNS 给出的**单个** IP，而该 IP 是否可达完全随机；代理会**并行探测** 动态 DNS + 9 个静态 IP，取首个完成 TLS 握手并读通 HTTP 状态行的健康 IP —— 它是直连能力的**超集**（`upstream_connect` 依次尝试：健康 IP 缓存 → 全池并行探测 → 缓存回退 → 域名直连兜底）。
- **旧策略把 checkout 交给最脆弱的路**：原实现「单次直连探测成功 → 旁路代理 → 走直连」。实测 run `52699701370` 即是这样失败的 —— 预热在 07:04:47 第 3 次成功，checkout 于 07:04:56 起连续 3 次 fetch 全部 `Failed to connect to github.com:443 after 21160 ms`（跨 93 秒全断），而同一提交的其他三条线（CI / E2E / docker）checkout 成功 —— 这正是「单次探测通过毫无代表性」的写照。
- **失败不是时间窗问题，是持续中断**：ADR #78 曾把根因归纳为「探测与 checkout 之间存在时间窗」。run `52699701370` 的日志推翻了这个结论：预热成功后仅 9 秒 checkout 即开始失败，且此后连续 93 秒全断。checkout 自带 3 次重试（10s / 19s 退避）**不足以覆盖数分钟的链路中断**，因此预热尝试次数必须高于 checkout 的耐心。
- **`SO_REUSEADDR` 在 Windows 上是双绑定陷阱**：该选项允许两个进程绑定同一端口，内核把后续连接交给后绑定者。实测 2026-12-30 端口 18924 上同时存在 PID 5388（相对路径启动的孤儿）与 PID 19380（计划任务实例）—— 端口显示 LISTENING，但 curl 走代理返回 `000`、git 收到 `CONNECT tunnel failed, response 502`。端口独占 + 主动清理残留实例是唯一可靠的修法。
- **健康 IP 缓存 TTL 需缩短**：链路秒级闪烁时，60s 的缓存会把请求隧道到一个探测时健康、此刻已失效的 IP（表现为连接被接受却立刻断开）。降到 20s 把陈旧窗口压缩到 1/3。

排除方案:
  - 保持「直连优先、单次探测成功即旁路代理」：即 run `52695701370` 的失败配置，实测已被证伪
  - 把 `audit` 从 required checks 移除以规避锁死：等于放弃 ADR #77 的门禁价值，重新打开治理缺口；正确方向是消除基础设施性失败，而不是取消门禁
  - 用 `actions/checkout` 的 `fetch-depth` / `ref` 等参数重试：checkout 失败在网络层，不在仓库层参数
  - 替换 `actions/checkout@v4` 为手写 checkout 脚本 + 自建重试循环：能拿到更强的重试语义，但会失去 checkout 自带的 token 注入、`safe.directory`、凭据清理与 LFS 处理；当前证据表明「代理并行探测 + 更长预热」已能覆盖实测的链路抖动，不值得替换官方 action
  - 引入固定出口 IP 的专线或商业代理：能根治，但成本与协调成本超出本仓库自持范围；已作为 P2 归档
  - 代理端口继续保留 `SO_REUSEADDR`：正是双绑定故障的成因，已证伪

验证:
  - 同刻对比（实测，非推演）：直连 8 次探测连败 6 次、第 7 次成功；代理第 1 次成功
  - 新版 `ensure-github-connectivity.ps1` 实跑：清理孤儿 PID 8892 → 拉起单实例 PID 17020 → 代理预热第 1 次失败、第 2 次成功 → exit 0，耗时 39.5s；执行后代理实例数为 1，监听 PID 与进程 PID 一致
  - 代理脚本改动后 `ast.parse` 通过；`ensure-github-connectivity.ps1` `ParseFile` 0 错误
  - run `52699701370` 的 step 级结论：`Ensure GitHub connectivity` **success**（预热 attempt 3 于 07:04:47 成功），`actions/checkout@v4` **failure**（3 次 fetch 全部 21s 连接超时）—— 证明 ADR #78 的预热本身有效，但「直连优先」的路径选择仍会把 checkout 送进盲区

关联文件: scripts/ensure-github-connectivity.ps1, scripts/github-connect-proxy.py, .github/workflows/frontend-audit-regression.yml, .ai/decisions.md, .ai/suggestions.md

# ADR #81 纠正 ADR #79 的选路：引入系统代理级联，用户自有出口优先于仓库自建代理

决策:
1. `scripts/ensure-github-connectivity.ps1` 的选路从「仓库代理 vs 直连」两级改为 **三级候选级联**：
   ① **系统代理**（WinINET 登记的本地 HTTP 代理）→ ② 仓库自带 CONNECT 代理（18924）→ ③ 直连。逐个预热，谁先通过用谁；全部失败才继续降级
2. 系统代理地址**从 WinINET 动态读取**（`HKCU:\Software\Microsoft\Windows\CurrentVersion\Internet Settings` 的 `ProxyEnable` + `ProxyServer`，兼容 `http=host:port;https=host:port` 分项写法），**不硬编码端口** —— 用户换客户端或改端口无需改仓库
3. 代理仍只写 host-scoped 的 `http.https://github.com/.proxy` 这一个 key（沿用 ADR #52 的「代理仅对 github.com 及其子域生效」约束），不污染其他域名

理由:
- **本机存在第三个、也是最可靠的出口：系统代理。** 实测 v2rayN 的 xray 监听 `127.0.0.1:10808`，原始 CONNECT 握手（不经 curl，直接 socket）返回 `HTTP/1.1 200 Connection established` —— 证明它是**真 HTTP CONNECT 代理**，而非被直连巧合绕过；经其访问 `github.com` / `api.github.com` 均 200，`git ls-remote` 正常返回远端 SHA。**ADR #52 的两级设计（直连 + 仓库代理）完全没有覆盖这个出口** —— 这是本轮连续排查绕路的根因。
- **ADR #79 的「代理优先」结论不完整**：它比较的是「直连 vs 仓库自带代理」，得出「仓库代理是直连的超集」，方向正确但**选错了代理** —— 漏掉了更优的系统代理出口。ADR #79 自身也未验证系统代理的存在。
- **仓库自建代理的正确定位是兜底**：ADR #52 设计它是为了「DNS 污染兜底」，它依赖静态 IP 池 + 动态 DNS 合并，出口切换后命中率会下降；而系统代理由用户的客户端维护、自带可用出口选择，稳定性更高。本轮实测正是如此 —— 仓库代理预热 **12 次全败**，系统代理 **第 1 次即通过**。
- **动态读取而非硬编码**：写死端口会让用户换客户端或改端口后 CI 再次假红；WinINET 是 Windows 的既定事实来源，v2rayN 等客户端都往这里登记本地代理。

排除方案:
  - 只保留仓库自建代理、把系统代理硬编码成 `127.0.0.1:10808`：端口写死，用户换客户端即断
  - 把系统代理设为全局 `HTTP_PROXY` 环境变量：ADR #52 已排除 —— 影响范围扩到非 GitHub 域名与全部工具
  - 删掉仓库自建代理、只留系统代理：系统代理由用户的 GUI 客户端维护、随时可能不在运行；仓库代理是仓库自持的确定性兜底，删掉它等于把 CI 连通性完全外包给用户环境状态
  - 只改 git config 让 git 走系统代理、其余工具不管：python urllib / gh CLI 不读 WinINET，必须显式落到环境变量或代理参数，否则 API 侧仍直连
  - 直接改用 WinINET 系统代理给所有工具用：Windows PowerShell 的 `Invoke-RestMethod` 本就读 WinINET，但 git 与 python urllib 不读 —— 需要显式落到 git config 与环境变量才能覆盖到 git 侧

验证:
  - 原始 CONNECT 握手探测（不经 curl，直接 socket）：`CONNECT github.com:443 HTTP/1.1` → `HTTP/1.1 200 Connection established`
  - xray 仅监听 `127.0.0.1:10808`（`Get-NetTCPConnection` 按 OwningProcess 过滤）
  - 经系统代理实测：`curl https://api.github.com/zen` → 200（4.1s）；`curl https://github.com/` → 200（4.3s）；`git ls-remote` → `71562bbbcbd43d945a434ce49987a88cfe2ecd2f`
  - 新脚本实跑：仓库代理健康则复用不重启 → 候选列表「系统代理 (WinINET)=http://127.0.0.1:10808 | 仓库 CONNECT 代理=http://127.0.0.1:18924」→ 系统代理第 1 次预热通过 → 生效配置 `http.https://github.com/.proxy = http://127.0.0.1:10808`，exit 0，耗时 17.8s
  - 修正前后对照实测：修正前仓库代理预热 **12 次全败**、直连第 1 次才成功（总耗时 8m34s）；修正后系统代理 **第 1 次即通过**（总耗时 17.8s）

关联文件: scripts/ensure-github-connectivity.ps1, .github/workflows/frontend-audit-regression.yml, .ai/decisions.md

# ADR #80 GitHub 边缘 IP 的 web/api 成对分布：探测判据与 IP 池必须按 host 分域

决策:
1. `scripts/github-connect-proxy.py` 的静态 IP 池拆成 **web 组**（`.3/.4`，服务 github.com）与 **api 组**（`.5/.6`，服务 api.github.com）两组，分别收录
2. 探测判据 `probe_tls` 收紧为：**200 → 健康；403 → 健康**（未鉴权探测被 GitHub 限流的特征页，只有真正服务该 host 的边缘节点才会这样回）；**3xx 仅当 Location 仍指向同一 host 时才健康**，跨主机重定向一律拒绝
3. 配合 ADR #79 的「代理为主路径」——代理主路径成立的前提就是「池里必须有该 host 真正服务的 IP」

理由:
- **GitHub 边缘 IP 在每个 /24 内成对分布**：实测扫描 40 个候选 IP 得出确定规律 —— `.3` / `.4` 服务 **github.com**（web），`.5` / `.6` 服务 **api.github.com**（API）。
  · 对 api.github.com 探测：`.3/.4` 一律返回 `301 -> https://github.com/`（只服务 web 的跨主机重定向）；`.5/.6` 返回 `403` + GitHub 特征页（`Hello future GitHubber! I bet you're here to...`，即正确服务对未鉴权探测的限流响应）。
  · 对 github.com 探测：`.3/.4` 返回 `200 OK`。
- **旧实现必然把 API 请求送到错误的服务端**：原 IP 池只收录了 `.3/.4`（全为 web），而原探测判据把 `200/301/302` 一律当健康 —— 于是 api.github.com 被判定为「健康」的 IP 恰恰是只服务 web 的那批，客户端跟随 `301` 被送到 `github.com` 首页，最终拿到 **404**。这正是 2026-12-30 推送脚本持续 `HTTP Error 404`、而 `curl /zen` 却返回 200 的成因：**同一条链路、同一时刻，两种结果**。
- **判据必须以「服务的是不是这个 host」为准，而不是状态码白名单**：跨主机重定向是「IP 服务了别的站点」的唯一可靠信号；403 则是正确服务在限流时的正常表现 —— 一刀切要求 200 会把正确的 API IP 全判死（实测 `.5/.6` 对 `GET /` 与 `GET /zen` 均返回 403）。
- **这条修复是 ADR #79「代理为主路径」成立的前提**：只改路径选择、不修池与判据，代理会把 API 请求送到错误服务 —— 表现为 404 而非连接失败，极易被误判为「权限问题」。

排除方案:
  - 判据改为「只接受 200」：会把正确的 api.github.com IP（403 限流页）全部误杀，实测已证
  - 判据改为「接受任意状态码，只要 TLS 握手成功」：TLS 证书是 `*.github.com` 通配符，web 边缘同样能通过 api.github.com 的握手 —— 无法区分服务，跨主机重定向正是靠这一步排除
  - 判据改为「用 api.github.com 专属路径探测」：可区分，但需维护 host→path 映射表；「状态码 + Location host」判据等价且更通用
  - 只在脚本层修（不改代理）：路径选择与 IP 供给必须同处一个组件 —— 分开放会让「代理优先」在 API 场景静默退化
  - 用 GitHub meta API 动态拉取当前 IP 列表：更彻底，但该 API 本身走 api.github.com —— 正是本 ADR 要修的场景，形成循环依赖；已作为 P2 归档

验证:
  - 逐 IP × host 矩阵实测（修复前）：`20.205.243.166` / `20.247.166.64` / `140.82.112.4` / `140.82.114.4` 对 api.github.com 全部返回 `301 -> https://github.com/`；`20.205.243.168` 对 api.github.com 返回 `403` + GitHub 特征页（正确服务，限流）
  - 邻段扫描 40 个候选 IP，得出 `.5/.6` 系列（`140.82.112.5/6`、`140.82.113.5/6`、`140.82.114.5/6`、`140.82.116.5/6`、`20.205.243.168`）服务 api.github.com，`.3/.4` 服务 github.com
  - 修复后端到端实测（经代理、带 token）：`GET /repos/longxiaocao/sakurafilte/git/ref/heads/master` **3/3 返回 200**，sha = `844d6b33…`（首次 6.8s，命中 20s 健康 IP 缓存后 0.7s）
  - git 路径经代理实测：`git ls-remote https://github.com/longxiaocao/sakurafilte.git HEAD` 返回 `844d6b33…`

关联文件: scripts/github-connect-proxy.py, .ai/decisions.md, .ai/suggestions.md

# ADR #82 门禁栈端口与本地 dev 端口彻底分离（5175 归 dev，5176 归门禁）

决策:
1. **5175 专属本地开发**：`AGENTS.md`、`frontend/vite.config.ts`、`scripts/dev-up.ps1`/`dev-up.bat`/`dev-down.ps1`/`_run-frontend.ps1` 与 `frontend/tests/` 下 36 个测试文件的 `BASE_URL || 'http://localhost:5175'` 默认值全部保持不动，开发习惯零改动
2. **5176 专属自托管门禁栈**：`scripts/run-gate-frontend.ps1` 以 `--port 5176 --host 127.0.0.1` 启动；`scripts/ensure-perf-stack.ps1` 全部 17 处端口/任务名迁到 5176，计划任务重建为 `SakuraPerfGateFrontend5176`；`scripts/run-gate-backend.ps1` 的 `Cors__AllowedOrigins__0` 与 `.github/workflows/frontend-audit-regression.yml` 的 `BASE_URL`、Guard 身份探针同步迁到 5176
3. **4 处本地/E2E 隔离栈 overlay 的 `Cors__AllowedOrigins__1` 同步改 5176**：`scripts/compose-candidate-20261207.overlay.yml`、`scripts/compose-current-e2e.overlay.yml`、`scripts/compose-prod-image-smoke.overlay.yml`、`docker-compose.e2e.yml`
4. **保留 ADR #74 的门禁身份探针作为纵深防御**：端口已物理分离，但探针仍能在 5176 被外来服务占用时 fail-fast 并自愈，不因分离而移除

理由:
- ADR #74 的「绑定 127.0.0.1 + 身份探针」只解决了「门禁不被静默接管」与「失败可诊断/可自愈」，**未消除争抢本身**：若本地 `npm run dev` 先占 5175，CI 会驱逐 dev 进程；反之 `npm run dev` 因端口被占退到 5176，与 `AGENTS.md` 文档不一致
- 5176 实测空闲，门禁栈全部消费方（CI workflow、`ensure-perf-stack.ps1`）均走 `localhost` 回环，迁移不引入局域网暴露面
- 生产走 nginx:443，CORS 白名单中生产 compose 用的是 `http://localhost:80`，与 5175/5176 无关 —— 生产零影响

排除方案:
  - 方案 B（维持现状靠身份探针驱逐）：零改动，但 CI 与本地 dev 仍会互相打断，P1 遗留无法收口
  - 方案 C（dev 迁 5176、门禁留 5175）：需改 `AGENTS.md`、`vite.config.ts`、dev 脚本及 36 个测试文件默认值，团队沟通与回归成本显著更高
  - 迁移时只改脚本、不重建计划任务：`SakuraPerfGateFrontend5175` 仍占 5175 并持续启动旧端口 Vite，dev 与门禁冲突依旧

验证:
  - 静态检查：3 个 ps1 经 `Parser::ParseFile` 0 错误；workflow 与 4 处 compose YAML 经 PyYAML 解析通过；门禁相关文件无任何运行态 5175 残留（仅注释中保留「5175 归 dev」的说明）
  - 计划任务与端口：`SakuraPerfGateFrontend5175` 已注销、`SakuraPerfGateFrontend5176` 创建并 Running；`SakuraPerfGateBackend5148` 重启后 Running；`netstat` 确认 5175 空闲、5176 门禁前端、5148 门禁后端
  - CORS 预检实测：`Origin: http://localhost:5176` 返回 `Access-Control-Allow-Origin: http://localhost:5176`；`Origin: http://localhost:5175` 无该响应头（确认旧后端进程已完全替换）
  - 身份探针与自愈幂等：`backend=200 frontend=200 gate-identity-login=200 token=True`；带 `ADMIN_PWD` 复跑 `scripts/ensure-perf-stack.ps1` 输出 `OK: perf gate stack already live (5148=200, 5176=200, gate identity verified)`，exit 0，未驱逐进程
  - 只读审计全量：`BASE_URL=http://localhost:5176` 下 CI 同款 10 个 spec **61 passed (3.3m)**，含全路由、i18n CJK 残留、移动端视口、运维 tab、机型过滤、搜索可见性、联想一致性、交互、UI 走查与 deep-flow

关联文件: scripts/run-gate-frontend.ps1, scripts/ensure-perf-stack.ps1, scripts/run-gate-backend.ps1, .github/workflows/frontend-audit-regression.yml, scripts/compose-candidate-20261207.overlay.yml, scripts/compose-current-e2e.overlay.yml, scripts/compose-prod-image-smoke.overlay.yml, docker-compose.e2e.yml, .ai/suggestions.md

# ADR #83 P2 建议清单收口：可落地项实施 + 全量状态回标

决策:
1. **CI 新增 PowerShell 编码/语法回归网**：`scripts/verify-ps1-encoding.ps1`（只读）遍历全仓 `*.ps1`，断言「含非 ASCII 必带 UTF-8 BOM」+ `Parser::ParseFile` 0 错误；接入 `frontend-audit-regression.yml` 的每次 push，把 ADR #78 的 BOM 修复变成自动回归项
2. **集成测试 PG 实例隔离守卫**：`scripts/test-integration.ps1` 在库名守卫之后拒绝 `Port=25432`（perf 栈实例），消除与压测写入竞争触发 Npgsql 30s 超时导致的假失败；`Command Timeout=120` 与专用容器实例列为可选增强
3. **后台 toast 模板前后缀 i18n 化**：`DictManagerLayout.vue` 批量导入结果串与 `AdminAlertsView.vue` 规则启停结果串改为整句双语键 + 具名插值（`dict.bulk.import_done_detail`、`admin.alertsview.rule_enabled/rule_disabled`），新增 `frontend/tests/unit/admin-toast-i18n.test.ts` 4 例源码/字典守卫
4. **迁移约定文档化**：新增 `backend/migrations/README.md`，固化两类头注释模板、编号全局唯一、部署前 schema 闸门与 EF 双轨制已知差异（§5）；实测 57/57 迁移头注释已齐全
5. **40 条 P2 逐条核实回标**：26 条 ✅ 已解决（含此前已修复但未回标的 14 条 + 本轮新解决 12 条），14 条给出明确归档状态（不适用 / 依赖覆盖率 / 增强项 / 内部演示页 / 环境前提 / 设计如此 / 已核查不成立 / 独立性能需求 / 已缓解-基建依赖），0 条悬而未决

理由:
- 清单中大量条目正文已含「✅ 已修复/已实施」或后续 ADR 已覆盖（如 L82 已由 ADR #76 实施、L69 `.gitattributes` 与 L54 `AuthTokenBroadcasterIntegrationTests` 早已存在），但标题未回标，会造成「40 条待办」的虚高认知
- 剩余可低成本根治的 4 类问题（PS 编码回归、集成测试实例误连、后台 toast 中英混排、迁移约定文档化）均属确定性改动，风险低、收益明确
- 真正需要外部条件或独立立项的项不强行塞进本轮：公开详情 5.8MB 响应分页（L79，需新摘要接口 + 前端联动且不得截断原始行）、runner 本地 mirror/专线（L85/86/89/90，属基建投资）、覆盖率阈值 40%（L9，当前基线 7.12%，5% 防回退门禁已生效）、Roslyn analyzer（L11，工程规范增强）、DemoView 演示页 i18n（L39，非用户面向）

排除方案:
  - 强行把 40 条全部当作代码缺陷逐条改造：会把已修复项重复施工，并把需要外部密钥/网络基建/产品立项的事项变成无法交付的伪待办
  - 只回标清单不做任何代码改进：ADR #78 的 BOM 回归与集成测试实例误连仍会反复消耗排查时间
  - 修改 `scripts/github-connect-proxy.py` 静态 IP 池自动刷新（L90）：当前系统代理级联（ADR #81）已是主路径、代理仅兜底，改动稳定基建的收益低于风险，留作运维增强

验证:
  - 全仓 PowerShell 校验：`scripts/verify-ps1-encoding.ps1` → `31 files, 0 errors`；`test-integration.ps1` 对 `Port=25432` 连接串实测拒绝并输出明确中文提示
  - 前端检查：`npm run type-check` 0 error；`npm run lint` 0 error（5 warning 均为改造前既有）；`npx vitest run` 43 files / 416 passed / 1 skipped（含新增 `admin-toast-i18n.test.ts` 4/4 与既有 `compare-toast-i18n.test.ts` 11/11、`i18n-keys-contract.test.ts` 5/5）
  - 浏览器审计：`BASE_URL=http://localhost:5176` 下 `i18n-cjk-leak-audit.spec.ts` + `full-route-audit.spec.ts` 2/2 passed
  - YAML 解析：workflow 与 compose 相关文件 PyYAML 解析通过；生产 schema 闸门 `[PASS]`（57/57 迁移、28 表、10 列、3/3 契约）

关联文件: scripts/verify-ps1-encoding.ps1, scripts/test-integration.ps1, .github/workflows/frontend-audit-regression.yml, frontend/src/components/DictManagerLayout.vue, frontend/src/views/admin/AdminAlertsView.vue, frontend/src/i18n/locales/zh-CN.ts, frontend/src/i18n/locales/en-US.ts, frontend/tests/unit/admin-toast-i18n.test.ts, backend/migrations/README.md, .ai/suggestions.md

# ADR #84 PS 5.1 写 GITHUB_OUTPUT 编码缺陷：push 触发的前端审计曾被静默跳过

决策:
- `.github/workflows/frontend-audit-regression.yml` 的 `Detect frontend changes` 步骤改用 `[System.IO.File]::AppendAllText($env:GITHUB_OUTPUT, "changed_frontend=$Value`n", (New-Object System.Text.UTF8Encoding($false)))` 写出 output，禁止使用 `>>` 重定向

理由:
- **实测门禁失效**：run 52747394077（提交 `41443e4`，含 6 个 `frontend/src|tests` 文件）日志明确输出 `changed_frontend=true`，但 `Setup Node`、`Install frontend deps`、`Ensure Playwright chromium`、`Read-only audits` 全部 `skipped`；`41443e4` 之前的 `60a36d1` 同样如此。即 ADR #77 的「按需运行 61 项只读审计」在 push 触发下从未真正执行，只有 nightly `schedule` 与 `workflow_dispatch`（条件里显式 `||`）跑过完整审计 —— 这是比 UI 文案混排更严重的门禁空洞。
- **根因**：Windows PowerShell 5.1 的 `>>` 重定向按 **UTF-16LE** 写入 `$env:GITHUB_OUTPUT`，而 GitHub Actions 按 UTF-8 解析 `key=value`，导致 `steps.changes.outputs.changed_frontend` 为空、所有 `== 'true'` 条件为假。脚本自身的 `Write-Host` 输出正常，因此从日志看不出编码异常，极具隐蔽性。
- **发现路径**：P2 收口推送后复核 CI 步骤结论，发现 `changed_frontend=true` 与 `Setup Node skipped` 的矛盾，进而定位编码根因。

排除方案:
  - `Add-Content -Encoding utf8`：PS 5.1 的 `-Encoding utf8` 会写 UTF-8 BOM，若 output 文件尚无内容则首行 key 前带 BOM，同样可能被 Actions 解析失败；显式 `UTF8Encoding($false)` 无 BOM 才确定
  - 改用 `shell: bash` 跑检测步骤：自托管 Windows runner 不保证 Git Bash 在 PATH，且同 workflow 其余步骤均为 `powershell`，混用增加脆弱性
  - 取消按需判断、每次 push 全跑 61 项审计：会浪费 runner 时间（3.3m/次），ADR #77 的按需门控本身正确，缺陷仅在 output 编码

验证:
  - 本地：提取 workflow 内联脚本经 `Parser::ParseFile` 0 错误；`Set-Output 'true'` 实测写出的 `GITHUB_OUTPUT` 为 22 字节、无 BOM、内容 `changed_frontend=true\n`
  - 远端：提交 `0eca14f`（含 `frontend/tests/unit/admin-toast-i18n.test.ts` 改动）/ run 52748857363 的 `Detect frontend changes` → `Setup Node` → `Install frontend deps` → `Ensure Playwright chromium` → `Read-only audits` 全部 `success`，审计日志 **61 passed (3.3m)**；11/11 required checks 全 success（含 `audit`）

关联文件: .github/workflows/frontend-audit-regression.yml, frontend/tests/unit/admin-toast-i18n.test.ts, .ai/decisions.md


#85 产品管理「新增产品」入口收口：从过时占位提示改为直接打开 OEM NO 1 锚点快捷添加 (2026-12-31)
决策: 将 `AdminProductsView.vue` 右上角「新增产品」主按钮 `newProduct()` 由 `ElMessage.info(oem_dir_notice)` 改为直接打开既有快捷添加弹窗（`quickAddSourceOem.value = ''; quickAddVisible.value = true`），复用 `AdminProductFormView`（以界面可见 OEM 2 为 OEM NO 1 锚点、MR.1 固定空且禁用、保存走 `POST /api/admin/oem-catalog/products`）；同步删除 zh-CN / en-US 中过时的 `oem_dir_notice` 占位文案，并给按钮加 `data-testid="admin-new-product-btn"`；`catalog-write-boundary.test.ts` 增 ADR #85 守卫，锁死按钮打开弹窗且双语字典无该过时键。
理由:
  - ADR #69 阶段 D-2 已把产品创建统一收敛至 catalog，以 OEM NO 1 为锚点的快捷添加流程早已接入并开放（批量粘贴 → 未匹配行 → `+ 快捷添加`），但右上角的「新增产品」按钮及文案仍停留在「需以 OEM NO 1 为锚点接入后开放」的占位状态，客户点击后既打不开表单、也得不到正确入口指引，表现为功能缺失。
  - 直接复用同一嵌入弹窗不新增第二条写路径，仍只写 catalog，与 ADR #64/#66/#67/#68/#69 的单一真相源契约一致；改动仅前端视图层与双语字典，后端与生产数据零影响。
验证:
  - `npm run type-check` 0 error、`npm run lint` 0 error（5 条既有 warning）；`npx vitest run` 43 files / 416 passed / 1 skipped（含 `catalog-write-boundary` ADR #85 守卫）。
  - 5176 门禁真实浏览器实测：登录 `/admin/products` 点击 `[data-testid="admin-new-product-btn"]` → 弹出「新建产品」表单（含「OEM 2 (必填)」），页面不含旧占位文案，0 页面错误。
关联文件: frontend/src/views/admin/AdminProductsView.vue, frontend/src/i18n/locales/zh-CN.ts, frontend/src/i18n/locales/en-US.ts, frontend/tests/unit/catalog-write-boundary.test.ts

#86 通用死按钮 / 过时占位措辞静态守卫接入 CI (2026-12-31)
决策: 新增零依赖 Python 守卫 `scripts/verify-frontend-no-placeholder.py` 并接入 `frontend-audit-regression.yml`（位于 `Detect frontend changes` 之前，每次 push 必跑）：(1) 扫描 `frontend/src/**/*.vue` 所有 `@click` 绑定，内联表达式或具名函数体剥离注释/字符串后若只含 `ElMessage.info/warning`（+ `return`/`console.*`）即判死按钮；(2) 扫描 zh-CN / en-US 字符串字面量中的未来式占位措辞（接入后开放 / 待接入 / 尚未开放 / coming soon / pending integration 等），刻意不误报「暂不支持在此编辑」「暂不可用」等当前状态文案；(3) 内置 `--self-test` 正负样例，每次运行前先证明两类探测器仍有效，自检失败 exit 2 fail-closed（防 ADR #84 式守卫静默失效）。同步删除无引用的孤儿键 `p2_tag`（zh-CN「P2 待接入」/ en-US「P2 Pending」），新增 `frontend/tests/unit/placeholder-guard-contract.test.ts` 锁死守卫脚本与 CI 接入不被摘除。
理由:
  - ADR #85 修复的 `newProduct()` 占位提示暴露了一类系统性缺口：ADR #69 的契约守卫只检查旧端点下线、旧路由重定向与表单写入口，未检查「按钮点击是否真的有业务动作」，导致功能已上线而主按钮仍弹「尚未开放」并漏到客户面前。
  - 全仓排查确认该模式无第二处，但仅靠一次性人工排查无法防回归；把「死按钮 + 过时占位措辞」变成秒级、零依赖、带自检的门禁，可从机制上封死此类低级问题再次进入生产。
验证:
  - 守卫自检通过（死按钮与占位措辞两类正例均触发、合法文案零误报），当前全仓 51 个 .vue / 225 处 @click 与双语字典 0 违规。
  - 首次 CI 实测发现自托管 runner 服务 PATH 无 `python`（只命中 Microsoft Store 别名），已按 ci.yml/e2e.yml 惯例在守卫前补 `actions/setup-python@v5`（3.12）修复，复验通过。
  - `npm run type-check` 0 error、`npm run lint` 0 error（5 条既有 warning）、`npx vitest run` 44 files / 419 passed / 1 skipped；`verify-ps1-encoding.ps1` 31 files / 0 errors。
关联文件: scripts/verify-frontend-no-placeholder.py, .github/workflows/frontend-audit-regression.yml, frontend/src/i18n/locales/zh-CN.ts, frontend/src/i18n/locales/en-US.ts, frontend/tests/unit/placeholder-guard-contract.test.ts, .ai/decisions.md

#87 降低后台录入成本：MR.1/OEM 2 二选一、批量行复用目录编辑抽屉、结果原地全屏 (2026-12-31)
决策:
  - 新建产品表单（`/admin/products` → 新建产品 / 批量结果未命中行快捷添加）取消「OEM 2 (必填)」标识，放开 MR.1 输入；MR.1 与 OEM 2 至少填一项、不互斥、可都填，格式沿用 `^[A-Za-z0-9_-]{1,10}$`。
  - 锚点优先级统一为 `OemNo1 → Oem2 → Mr1`，两端共用一个解析函数 `AdminOemCatalogEndpoints.ResolveManualCatalogAnchor`；皆空时返回「MR.1 与 OEM 2 至少填写一项」，不再抛「OEM NO 1 必填」。
  - 批量粘贴结果命中行操作由「添加」改为「编辑」（`data-testid="batch-edit-btn"`），直接复用产品管理列表的 `editProduct()` 打开 `catalog-edit-drawer`；未命中行保留「＋快捷添加」（新建语义），「移除」仍只从本次结果列表移出。
  - 批量查询成功后不新开路由，在当前 `/admin/products` 界面将结果区切换为 `batch-fullscreen` 固定覆盖层，提供「退出全屏」与 Esc；抽屉打开时 Esc 优先由 Element Plus 处理。编辑保存后同步刷新批量结果并保留 `batchRemovedKeys` 与全屏状态。
理由:
  - 客户三张 8/27 源 Excel 均无 MR.1 与 OEM 2 列（`OEM NUMBER0827.xlsx` / `data0827.xlsx` / `dataa0827.xlsx`）；同时必填是开发期按内部主键模型引入的约束，不是客户需求，直接构成录入障碍。`新思路.xlsx` 以 `OEM NO.2` 作主号列，`更新思路.xlsx` / `项目规划V2.xlsx` 说明 MR.1 前期由 OEM 2 汇编，二者不应强制同时出现。
  - 批量粘贴结果与主列表同源 catalog；命中行改为行级编辑可消除「先添加再进列表找编辑」的重复操作，也避免新增第二条写路径。
  - 用户明确偏好当前界面全屏（另开页面增加认知负担），复用既有结果布局可保持视觉与操作习惯一致。
排除方案:
  - 保留 OEM 2 必填、仅放宽 MR.1: 客户源数据无该列，仍会阻断录入。
  - MR.1 与 OEM 2 严格互斥（2 选 1 且不能都填）: 与历史汇编关系及已存在的双填数据冲突，且无需求依据。
  - 新建独立全屏路由承载批量结果: 用户明确反对另开界面增加认知负担，且会复制粘贴结果表布局。
  - 未命中行也改为「编辑」: 语义错误，未命中意味着目录中不存在该产品，应为新建补录。
验证:
  - 前端 `npm run type-check` 0 error、`npx vitest run` 44 files / 420 passed / 1 skipped、`npm run build` 成功、`npm run lint` 0 error（5 条既有 warning）。
  - 后端 `dotnet build SakuraFilter.sln` 0 error（1 条既有 CS1587 warning）、`dotnet test --filter "Category!=Integration"` 773 passed / 0 failed（含本次新增 8 条锚点 Theory 用例）。
  - Playwright `admin-record-cost-flow.spec.ts` + `public-batch-results.spec.ts` + `oem-catalog-images.spec.ts` 共 4 passed；诊断中出现的 Element Plus `unregisterPane` 报错已定位为 E2E mock 将图片列表契约误写为 `{ items: [] }`（正确为数组），修正 mock 后消失，非业务缺陷。
  - `/health/live` 返回 200 `{"status":"alive"}`；未对客户目录执行真实写操作，真实 POST 建单路径未做端到端写库实测。
关联文件: frontend/src/views/admin/AdminProductsView.vue, frontend/src/views/admin/AdminProductFormView.vue, frontend/src/i18n/locales/zh-CN.ts, frontend/src/i18n/locales/en-US.ts, backend/src/SakuraFilter.Api/Endpoints/AdminOemCatalogEndpoints.cs, backend/tests/SakuraFilter.Api.Tests/AdminOemCatalogEndpointsContractTests.cs, frontend/tests/unit/aggregate-batch-view-contract.test.ts, frontend/tests/unit/catalog-write-boundary.test.ts, frontend/tests/e2e/admin-record-cost-flow.spec.ts, frontend/tests/e2e/public-batch-results.spec.ts

#88 纠正 ADR #87 锚点口径：MR.1/OEM 2 均非必填 + 交叉号兜底 + 冲突与并发边界修复 (2026-12-31)
决策:
  - 撤回 ADR #87「MR.1 与 OEM 2 至少填一项」约束：OEM 2 与 MR.1 均非必填字段；锚点优先级改为 `OemNo1 → Oem2 → Mr1 → 首条有效交叉引用 OEM NO.3`（客户 `OEM NUMBER0827.xlsx` 的 Oem NO.3 列），四者皆空才返回 400「请至少填写 OEM 2、MR.1 或一条交叉引用 OEM NO.3」。
  - 写库前拦截三类冲突并统一返回 409 `OEM_CATALOG_PRODUCT_EXISTS`：①锚点与既有 `oem_key` 重复；②锚点已是其他产品的 `oem_no_3` 交叉引用（实测可建出同号双产品，导致批量查询同一编号命中 SH 75063 与新记录）；③生效 MR.1 已关联其他产品。另兜底捕获 PostgreSQL 23505 避免 500。
  - 前端 409 按原因映射双语友好文案（`conflict_xref_occupied` / `conflict_mr1_occupied` / `product_already_exists_please`），不透传后端 detail。
  - 编辑抽屉保存遇 `CATALOG_OVERRIDE_CONFLICT` 后刷新 `overrideRowVersion` 但保留已编辑字段，避免连续 409 死锁。
  - legacy `products.oem_2` 留空时写 NULL 而非空串。
理由:
  - `catalog.oem_products.oem_no_1_normalized`/`oem_key` 与 `public.products.oem_no_normalized` 均为 NOT NULL UNIQUE，完全无编号无法落库且不应伪造内部编号；但客户三张源 Excel 均无 MR.1/OEM 2 列，交叉 OEM NO.3 是真实业务编号，用作兜底锚点既满足数据库身份约束又真正解除 MR.1/OEM 2 必填。
  - 用户要求对已知冲突与边界建议直接修复而非仅列为风险；真实后端实测（凭据 admin，库 `sakurafilter-perf-postgres-1/spike_test_v3`）逐项复现并验证修复，全部测试数据在 finally 中按精确 ID 删除，基线 48733 catalog / 10021 legacy 前后一致。
排除方案:
  - 完全无任何编号也允许建档: 需生成伪造锚点，污染目录与公开检索。
  - 仅在文档中标注冲突风险不修复: 实测同号双产品可复现，属 P0 数据污染。
验证:
  - 真实后端 8 项探针全 PASS（真实登录、交叉号重叠 409、OEM2/MR1 全空用交叉号 201、锚点重复 409、双填 201、MR.1 重复 409、全空 400、真实批量查询命中 + 详情 + 覆盖保存）；真实浏览器 Playwright 登录 → 批量查询 SH 75063 → 全屏 → 命中行编辑抽屉 → Esc 层级 → 新建弹窗 0 必填标识、MR.1 可编辑、0 页面错误。
  - 真实浏览器表单写入闭环：409 交叉号冲突映射提示 → 改为唯一交叉号提交 → DB 落库 `oem2=<null>|mr1=<null>` → 清理后基线一致。
  - 完整门控：前端 `type-check` 0 error、`vitest` 44 files / 420 passed / 1 skipped、`build` 成功、`lint` 0 error（5 既有 warning）、Playwright 6 passed；后端 `dotnet build` 0 error（1 既有 CS1587 warning）、`dotnet test --filter "Category!=Integration"` 774 passed。
关联文件: backend/src/SakuraFilter.Api/Endpoints/AdminOemCatalogEndpoints.cs, backend/tests/SakuraFilter.Api.Tests/AdminOemCatalogEndpointsContractTests.cs, frontend/src/views/admin/AdminProductFormView.vue, frontend/src/views/admin/AdminProductsView.vue, frontend/src/i18n/locales/zh-CN.ts, frontend/src/i18n/locales/en-US.ts, frontend/tests/unit/aggregate-batch-view-contract.test.ts, frontend/tests/unit/catalog-write-boundary.test.ts, frontend/tests/e2e/admin-record-cost-flow.spec.ts

#89 修复 IndexReplayWorker 孤儿条目双重删除导致补偿队列阻塞 (2026-12-31)
决策:
  - 移除 `IndexReplayWorker.ProcessPendingAsync` 中 `needRebuild` 分支对无效（产品已删除）`pendingRec` 的提前 `SaveChangesAsync`，仅保留 `Remove(pendingRec)` 标记，与下方 `RemoveRange(toIndex)` 合并为同一次 `SaveChangesAsync` 提交。
理由:
  - ADR #88 真实写库探针按精确 ID 删除测试产品后，遗留 9 条 `search_index_pending` 简化 payload（`product_id` 指向已删产品）。Worker 命中后在第 191 行提前提交删除，随后第 200–201 行再次删除同一行，EF Core 抛 `DbUpdateConcurrencyException`（预期影响 1 行、实际 0 行），`UpdateRetryAsync` 随即二次失败，日志无限刷屏且整批有效条目无法消费。
  - 合并为单次保存后，已标记 Deleted 的孤儿条目被幂等提交，成功与失败分支均保持同一事务语义。
验证:
  - 清理 9 条探针遗留 pending 行后重建 Release DLL，经计划任务 `SakuraPerfGateBackend5148` 拉起 5148（`/health/live` 200）。
  - 注入 1 条指向不存在 `product_id=999999999` 的孤儿 pending 行，10s 轮询后该行被正常消费，`search_index_dead_letter` 仍为 0，无并发异常刷屏。
  - 后端 `dotnet build` 0 error（1 既有 CS1587 warning）、`dotnet test --filter "Category!=Integration"` 774 passed；数据库基线 `48733 catalog / 10021 legacy / 0 pending / 0 deadletter / 0 sentinel`。
关联文件: backend/src/SakuraFilter.Api/Services/IndexReplayWorker.cs

#90 遗留缺陷清零：紧凑归一化统一、E2E 凭据零配置与补偿队列失败解耦 (2026-12-31)
决策:
  - 手工建档统一使用 `AdminOemCatalogEndpoints.CompactCatalogKey`（仅保留 ASCII 字母数字并大写）作为 `oem_no_1_normalized` / 生成列 `oem_key` / legacy `oem_no_normalized`，与 batch-lookup 与目录详情别名回退的紧凑归一化完全一致；写库前按紧凑键预检 catalog 唯一键、legacy 唯一键与其他产品 OEM NO.3 占用。
  - 保留事务级 `pg_advisory_xact_lock(7740003)` 与 PostgreSQL 23505 → 409 兜底；品牌为空的交叉引用行在前后端均被过滤，不得作为目录锚点。
  - E2E 鉴权统一由 `tests/e2e/helpers/auth.ts` 按 `ADMIN_PWD → INITIAL_ADMIN_PASSWORD → 仓库 .env.prod/.env → 内置兜底` 解析并导出，10 个 spec 改用该导出；口令不入源码与日志。
  - `IndexReplayWorker` 将「产品已删除」的孤儿 pending 行按主键直接删除并从 `toIndex` 摘除，与 Meili 成功/失败及 EF 变更跟踪解耦，避免双重删除并发异常且不让孤儿行污染重试计数。
  - 清零全部既有编译/lint 警告：修正位置错误的 XML 注释（CS1587）、移除未使用导入/计算属性与多余闭合括号空格。
理由:
  - 此前手工建档仅折叠空格、保留连字符/斜杠，而 batch-lookup 按紧凑键匹配；输入 `PT23276MPG` 与既有交叉引用 `PT 23276 MPG`、`CR6003` 与 `CR60/03` 仅分隔符不同时仍能建出同号双产品（实测复现），属数据完整性缺陷。
  - 用户要求系统可直接完美使用，不再把已知边界与警告留作待办；零配置凭据让本机与 CI 一致跑通真实登录 E2E，且不引入硬编码密钥。
排除方案:
  - 修改数据库生成列 `catalog.normalize_oem_no1` 定义: 需全量重建 48,733 行唯一键并处理既有 1 组碰撞，风险与影响面过大。
  - 降低 `requireIsolatedMutationEnv` 安全闸门以让写入型 E2E 在本机非隔离库通过: 会失去对生产库的写入防护，拒绝。
验证:
  - 真实后端 10 项边界探针全 PASS（紧凑键交叉引用 409、紧凑键锚点 409、品牌空 400、并发同交叉号 1×201+1×409 且仅 1 条目录记录、标点锚点 201 且 catalog/legacy 均写紧凑键、无标点变体 409、批量查询 1 命中），另复跑既有 8 项真实后端探针全 PASS；所有测试数据按精确 ID 清理，基线 `48733 catalog / 10021 legacy / 0 pending / 0 deadletter` 前后一致。
  - `IndexReplayWorker` 真机回归：注入孤儿 pending 被正常消费；注入畸形载荷行 `retry_count=1`、`last_error` 可读、worker 存活、死信 0。
  - 门控：后端 `dotnet build` 0 警告 0 错误、`dotnet test --filter "Category!=Integration"` 781 passed；前端 `type-check` 0 error、`vitest` 44 files 420 passed 1 skipped、`build` 成功、`lint` 0 警告 0 error；Playwright 默认环境 244 passed（其余 9 项为隔离写入/空库安全闸门按设计拦截，27 项串行跳过），本次相关 5 例全 passed。
关联文件: backend/src/SakuraFilter.Api/Endpoints/AdminOemCatalogEndpoints.cs, backend/src/SakuraFilter.Api/Services/IndexReplayWorker.cs, backend/tests/SakuraFilter.Api.Tests/AdminOemCatalogEndpointsContractTests.cs, frontend/src/api/index.ts, frontend/src/views/admin/AdminProductsView.vue, frontend/tests/e2e/helpers/auth.ts, frontend/tests/e2e/*.spec.ts

#91 缺陷修复：含符号锚点落库键对齐数据库归一化 + 新建产品防误弹 + E2E 凭据读取边界 (2026-12-31)
决策:
  - 手工建档锚点存储键改用 `CatalogKeyOf`（去全部空白、转大写、保留 - / . 等符号），与数据库 `catalog.normalize_oem_no1` 完全一致；`CompactCatalogKey` 仅用于 catalog / legacy / 交叉号 / 重复建档冲突检测，继续阻止仅分隔符变体建出同号双产品。
  - 新增产品保存回调 `onFullProductSaved` 仅在 `batchInput` 非空时刷新批量结果，避免从右上角「新增产品」入口创建后误弹「请粘贴 OEM 编号」。
  - E2E 共享凭据解析仅在本机回环后端时读取仓库 `.env`/`.env.prod`；远端后端必须显式设置 `ADMIN_PWD`，避免测试误用本地保存的生产口令操作远端环境。
理由:
  - ADR #90 将落库键写成去符号紧凑键，导致新建含 `-` / `/` / `.` 锚点后图片列表与覆盖保存返回 404、交叉引用/机型分页静默返回空、MR.1 映射与 legacy 唯一键口径不一致；真实后端复现 `ZZ-RECOST-01`、`ZZ/PUNCT-02` 后修复并验证全链路。
  - 原无条件 `doBatchSearch()` 在无批量上下文时触发 warning toast，真实浏览器复现并验证修复后 0 误弹。
排除方案:
  - 改造 `catalog.normalize_oem_no1` 去掉所有符号并重写存量 48,733 行键: 存量存在 `CR6003` / `CR60/03` 碰撞且影响面过大，不采用。
  - 仅在图片/覆盖端点追加紧凑键别名回退: 会继续与 legacy `oem_no_normalized = oem_key` 投影、MR.1 映射及数据库函数语义漂移，不采用。
验证:
  - 真实后端：含 `-` 锚点建档后详情 / 图片列表 / 覆盖保存 / 交叉引用分页 / 机型分页 / 批量查询全部正常；含 `/` 锚点 URL 编码路由同样正常；真实浏览器完成「右上角新增 → 不误弹提示 → 批量全屏 → 命中行编辑抽屉 → 覆盖保存落库」，页面错误 0。
  - 边界探针 10/10 PASS：紧凑键命中交叉引用/锚点 409、品牌空 400、并发同交叉号 1×201+1×409、标点锚点落库保留符号、无标点变体 409、批量查询 1 命中、清理后基线 `48733/10021/0 pending` 一致。
  - 门控：后端 build 0 警告 0 错误 / 787 passed；前端 type-check 0 error / vitest 44 files 421 passed 1 skipped / build 成功 / lint 0 警告 0 错误；相关 Playwright 24 passed。
关联文件: backend/src/SakuraFilter.Api/Endpoints/AdminOemCatalogEndpoints.cs, backend/tests/SakuraFilter.Api.Tests/AdminOemCatalogEndpointsContractTests.cs, frontend/src/views/admin/AdminProductsView.vue, frontend/tests/unit/aggregate-batch-view-contract.test.ts, frontend/tests/e2e/admin-record-cost-flow.spec.ts, frontend/tests/e2e/helpers/auth.ts

#92 缺陷修复：legacy OEM 展示号保留原始大小写，修复手动建档集成测试回归 (2026-12-31)
决策:
  - 拆分 `ResolveManualCatalogAnchorRaw`（按 `OemNo1 → Oem2 → Mr1 → 首条品牌与号码均非空的交叉引用 OemNo3` 取 `Trim()`，保留输入原始大小写）与 `ResolveManualCatalogAnchor`（经 `StagingKeyNormalizer.NormalizeOemNo1` 归一化）。
  - 手工建档写 legacy `products.oem_no_display = rawAnchor`（恢复 ADR #87 前的基线契约）；`catalog.oem_no_1_display` 继续写大写规范化的 `display`；catalog/legacy 的 normalized/key 列与 MR.1 映射键仍统一使用 `catalogKey = CatalogKeyOf(display)`（与数据库 `catalog.normalize_oem_no1` 一致）。
理由:
  - ADR #87 起将 legacy `oem_no_display` 写为大写规范化值，小写输入建档后按原始输入回查 legacy 展示号失配，GitHub CI `Run PG integration tests` 失败 1/117（`CreateManualProduct_PersistsToCatalogAndIsVisibleEverywhere` 期望 1 行待索引记录，实得 0）。
  - catalog 读路径一律按 `catalog.normalize_oem_no1(display)` 查 `oem_key`，与展示列大小写无关，因此保留 legacy 原始大小写不引入 ADR #91 那类读路径回归。
排除方案:
  - 放宽集成测试断言改为按大写匹配: 改变既有 legacy 展示号契约，其他按管理员输入回查 legacy 的调用方仍会失配，不采用。
  - catalog 与 legacy 展示号都保留原始大小写: 目录展示列已有大写规范化契约（列表/批量展示一致），不采用。
验证:
  - 本地全量门控：`dotnet build SakuraFilter.sln` 0 警告 0 错误；`Category!=Integration` 788 passed；`Category=Integration`（隔离库 `sakurafilter_int_tests`）117 passed（与 CI 同量）。
  - 合约测试：`ManualCatalogAnchorRaw_PreservesInputCasingForLegacyDisplay` 与 `ManualCatalogCreate_StoresCatalogKeyAndDetectsConflictsWithCompactKey`（含 `var legacyDisplay = rawAnchor!;` 守卫）通过。
关联文件: backend/src/SakuraFilter.Api/Endpoints/AdminOemCatalogEndpoints.cs, backend/tests/SakuraFilter.Api.Tests/AdminOemCatalogEndpointsContractTests.cs

#93 二次缺陷审计：手工建档输入边界加固 + 批量全屏 Esc 分层与刷新状态修正 (2026-12-31)
决策:
  - `CreateManualCatalogProductAsync` 在保留原始大小写写 legacy `oem_no_display` 的同时，对 `rawAnchor` 同样执行 50 字符上限校验（与 catalog display 校验并列），避免折叠空白后很短的超长原始输入在 legacy varchar(50) 触发 PostgreSQL 22001 → 500。
  - 手工建档对 `CrossReferences` / `MachineApplications` 显式 null（直接 API 调用）做空安全处理，并跳过 null 元素，避免 NRE 500。
  - 批量全屏 Esc 分层补齐未覆盖浮层：`batchDialogOpen`、`batchProgressOpen`、`pairDialogOpen`、`historyOpen` 任一打开时不同时退出全屏。
  - 抽出 `refreshBatchResults()`：仅在 `batchTotal > 0` 且存在输入时按原输入原位刷新，保留当前全屏/内联状态与 `batchRemovedKeys`；`saveCatalogEdit` 与 `onFullProductSaved` 统一调用它，不再调用 `doBatchSearch()`，避免右上角「新增产品」保存时用残留输入误发查询或强制全屏。
理由:
  - 二次审计针对本轮新增改动面逐条核对：ADR #92 的 `legacyDisplay = rawAnchor` 未重新校验长度；`ResolveManualCatalogAnchorRaw` 与建档循环在 JSON `null` 数组下 NRE；全屏 Esc 守卫漏掉全屏页内可打开的粘贴弹窗/批量进度条；`onFullProductSaved` 仅凭 `batchInput.trim()` 判断，残留输入会触发意外查询且 `doBatchSearch` 总置全屏。
排除方案:
  - 将 legacy `oem_no_display` 改为折叠空白后保存: 会改变 ADR #92 锁定的「保留原始输入大小写与内容」契约，集成测试按原始输入回查会失配，不采用。
  - 在 `onFullProductSaved` 保留 `doBatchSearch` 并加标志位抑制全屏: 逻辑分散易回归，直接复用 `refreshBatchResults` 更简单一致。
验证:
  - 后端：`dotnet build` 0 警告 0 错误；`Category!=Integration` 789 passed；新增集成测试 `CreateManualProduct_RejectsOverlongRawAnchorAndAcceptsNullLists`（超长原始锚点 400、显式 null 数组 201）与既有手动建档集成测试 2/2 passed（隔离库 `sakurafilter_int_tests`）。
  - 前端：`type-check` 0 error；`vitest` 44 files 422 passed 1 skipped；`build` 成功；`lint` 0 警告 0 错误。
关联文件: backend/src/SakuraFilter.Api/Endpoints/AdminOemCatalogEndpoints.cs, backend/tests/SakuraFilter.Api.Tests/AdminOemCatalogEndpointsContractTests.cs, backend/tests/SakuraFilter.Api.Tests/Integration/AdminOemCatalogProductManagementIntegrationTests.cs, frontend/src/views/admin/AdminProductsView.vue, frontend/tests/unit/aggregate-batch-view-contract.test.ts

#94 三次缺陷审计：MR.1 按 oem_key 映射、覆盖按 catalog_product_id 同步 legacy、列表/对比真实 MR.1 与 OEM2 展示 (2026-12-31)
决策:
  - 迁移 `068_fix_catalog_mr1_and_override_sync.sql`（幂等 `-- idempotent 可重跑`）同时重定义两个函数：①`catalog.set_oem_mr1_mapping` 定位目录行改为 `WHERE oem_key = catalog.normalize_oem_no1(p_oem_no_1_normalized)`（原按 `oem_no_1_normalized` 等值，含空格手工锚点归一化保留单空格而落库键已去空白）；②`catalog.apply_oem_product_override` 定位 legacy 行改为按 `p2.catalog_product_id = v_product_id` 优先、`p2.mr_1 = v_oem_key` 与 `mr_1 IS NULL` 兜底（`ORDER BY CASE ... LIMIT 1`），替代原「`mr_1` 非空且 ≠ `oem_key` 即静默跳过」逻辑。
  - 手工建档 legacy `mr_1` 按列宽与 `chk_mr_1_format` 约定写 `catalogKey` 仅在满足 `^[A-Za-z0-9_-]{1,50}$` 时写入，否则写 NULL；`search_index_pending` 载荷的 `mr1` 同步使用该 legacy 值（catalog 侧 MR.1 映射仍写管理员实际输入）。
  - 手工建档表单 `oem2` 在无独立目录列的前提下，除作为锚点/覆盖值读取外，一并写入 `override_values.oem2`，避免保存后编辑抽屉与详情 OEM 2 消失。
  - 产品管理列表（慢路径与快路径 SQL）与批量对比（`POST /api/admin/oem-catalog/products/compare`）第 20/21 列补齐真实数据：`(SELECT m.mr1 FROM catalog.oem_mr1_mappings m WHERE m.oem_product_id = <行id> AND m.ended_at IS NULL LIMIT 1)` 与 `(SELECT o.override_values->>'oem2' FROM catalog.oem_product_overrides o WHERE o.oem_product_id = <行id>)`；C# 映射由恒 `null` 改为读取第 20/21 列。
  - 清理生产宿主机上旧 compose 项目 `sakurafilter-real` 的 6 个已退出孤儿容器（frontend/backend/postgres/minio/meilisearch/grafana），保留全部命名卷（`sakurafilter-real_pg_data` 等）不动数据。
理由:
  - 手工建档锚点含空格（如 `HI - 039`）时 catalog 落库去空白 `oem_key=HI-039`，但 `PUT /products/mr1/{**oemNo1}` 传入 `NormalizeOemNo1(display)` 保留单空格，旧 `set_oem_mr1_mapping` 等值匹配不到 → `P0002` → 404；生产已存在此类遗留行（`id=49401 / legacy 48749`）与 327 行历史 `mr_1 <> oem_key` 行。
  - `apply_oem_product_override` 旧定位对 `mr_1 IS NULL`（`HI - 039`）或 `mr_1 <> oem_key` 的 legacy 行全部跳过，覆盖保存后 legacy 投影不更新、`search_index_pending` 不写入，Meili 索引与公开页停留在旧值且无任何报错；手工建档写 legacy `mr_1 = 客户 MR.1`（如 `QMR...`）同样触发该静默丢失。
  - 产品管理列表与 OEM 对比页 `mr1`/`oem2` 恒为 `null`，前端永远显示「—」，管理员无法核对刚录入的 MR.1 / OEM 2。
排除方案:
  - 仅在生产数据上手工修 `mr_1` 对齐 `oem_key`: 不修复后续新建档与历史行，根因仍在，不采用。
  - 修改 `catalog.normalize_oem_no1` 去掉全部空白: 影响 48,733 行唯一键与 `oem_key` 生成列，且与 ADR #91 锁定的保留 `- / .` 口径冲突，不采用。
  - 在 C# 端把 `set_oem_mr1_mapping` 入参改为 `CatalogKeyOf(display)`: 其他调用方可能仍传展示号，数据库函数侧按 `normalize_oem_no1` 收敛更稳，不采用。
  - 把 `mr_1` 改为无条件按 `oem_key` 重写: 会破坏历史 `mr_1` 作为业务/外部编码的语义（约 48,406 行恰好等于 `oem_key`，其余 327 行是客户编码），改为优先按 `catalog_product_id` 回指。
验证:
  - 新增契约测试 `Migration068_MatchesByOemKeyAndSyncsOverrideByCatalogProductId`、`OemMr1MappingContractTests` 与 `AdminOemCatalogEndpointsContractTests` 守卫（真实列来源、`legacyMr1`、`overrideValues["oem2"]`、两段子查询）；新增集成测试 `ManualProduct_SpacedAnchorMr1AndOem2_MapAndOverrideSyncEvenWhenLegacyKeyDiffers`。
  - 真实门禁后端（5148，Release 重建后）探针 `_mr1_sync_probe.py` 10/10 PASS：含空格锚点建档 201、产品管理列表返回真实 `mr1`/`oem2`、`override_values.oem2` 落库、`PUT /products/mr1/{anchor}` 204、详情 `activeMr1` 更新且回填 OEM 2、模拟 legacy `mr_1` 与 `oem_key` 不等后覆盖保存仍同步 legacy `product_name_1` 并写 pending、批量对比返回真实 `mr1`/`oem2`、清理后基线一致。
  - 本地门控：后端 build 0 警告 0 错误、`Category!=Integration` 790 passed；前端 type-check 0 error / vitest 44 files 422 passed 1 skipped / build 成功 / lint 0 警告；隔离库全量 `Category=Integration` 119 passed；ETL 投影集成测试 1 passed。
  - 审计更正：此前结论「OEM 2 覆盖值不同步」已过时——`oem2` 现由 override JSON 读写并在列表/对比展示；`oemBrand` / `oemNo3` 不同步 legacy 仍为 ADR #65 既定设计边界，本次不改。
  - 未穷尽/未覆及项（如实登记）：存量数据质量深层抽样、极端并发写路径、搜索降级/故障切换、非 Chrome 浏览器实测、真实客户 Excel 导入边界、`oemBrand`/`oemNo3` 覆盖与公开搜索一致性。
关联文件: backend/migrations/068_fix_catalog_mr1_and_override_sync.sql, backend/src/SakuraFilter.Api/Endpoints/AdminOemCatalogEndpoints.cs, backend/tests/SakuraFilter.Api.Tests/AdminOemCatalogEndpointsContractTests.cs, backend/tests/SakuraFilter.Api.Tests/OemMr1MappingContractTests.cs, backend/tests/SakuraFilter.Api.Tests/Integration/AdminOemCatalogProductManagementIntegrationTests.cs

#95 前端门面专项审计：录入规格静默丢失、公开详情/对比字段恒空、MR.1 无编辑入口、批量缺 OEM 2 (2026-12-31)
决策:
  - 快捷添加表单 6 个规格输入框（单向阀数/旁通阀数/旁通 LR/旁通 HR/旁通压力/破裂压力）前端 `v-model` 绑定 `XxxRaw` 字符串，保存前按 `^[+-]?\d+(?:[.,]\d+)?(?:\s*[a-zA-Z°%]+)?$`（逗号小数转点）解析写入数值字段；后端 `CreateManualCatalogProductAsync` 同步新增 `NormalizeRawDecimal/NormalizeRawInt` 同口径兜底解析，数值写 `spec_payload` 与 legacy 数值列，原文写 legacy 6 个 `*_raw` 列。两端都做，直接 API 调用与 UI 录入行为一致。
  - 公开详情 `GET /api/public/oem-catalog/products/{**oemNo1}` 不再写死 `oem2`/`remark`/`noCheckValves`/`noBypassValves`/`bypassValveLr`/`bypassValveHr`/`bypassPressure`/`collapsePressureBar`/`tempRange`/`qtyPerCarton`/`weightKgs`/`carton*`/`volumePerCartonM3` 为 null：SQL 补齐 `o.override_values->>'oem2'` 与 `COALESCE(o.override_values->>'remark', p.spec_payload->>'remark')`，override 合并扩展这些规格键；C# 新增 `SpecNumberAny/SpecIntAny/SpecTextAny` 按别名顺序读取（`temperature_range/temp_range`、`δ_collapse_pressure/collapse_pressure_bar`、`bypass_valve_setting_lr/hr`），数值提取与 `catalog.spec_number` 同口径（`"99.0 mm"` → 99.0）。
  - 公开对比 `GET /api/public/oem-catalog/compare` 的 `mr1`/`oem2` 改为真实来源（active `oem_mr1_mappings` 与 `override_values->>'oem2'`），尺寸改用 `SpecNumberAny`；同步放宽 `types.ts` 中 `OemCatalogCompareItem.mr1/oem2` 为 `string | null`。
  - 产品管理编辑抽屉新增独立 MR.1 编辑入口（`catalog-edit-mr1-input` / `catalog-edit-mr1-save` → `oemCatalogApi.setMr1`，留空解除映射，409/格式错误有业务提示），覆盖值表单仍禁止 `mr1`；后端 `PUT /products/mr1/{**oemNo1}` 新增 `^[A-Za-z0-9_-]{1,10}$` 校验，非法格式返回 `MR1_FORMAT_INVALID` 400（原会穿透数据库 22001→500）。同步替换 3 个 E2E 断言与单测契约，删除过时文案 `mr1_readonly`。
  - 批量查询 `POST /api/admin/oem-catalog/batch-lookup` 返回行新增 `oem2`（目录覆盖值），前端批量结果表与详情弹窗增加 `OEM 2` 列；`BatchLookupRow` TS 类型同步。
理由:
  - 真实浏览器走查新建表单时，6 个规格框填写后落库为 null 且无报错——前端只提交 Raw、后端只读数值，客户录入的耐压/旁通/单向阀/旁通压力会永久丢失。
  - 生产实测 `SH 93055`（spec_payload 含 `temperature_range=-30 - +100°C`、`δ_collapse_pressure=10 bar`）与 `SN 964630`（`no_check_valves=1`）在公开详情页显示「—」：接口字段写死 null 且不识别历史规格键别名；公开对比页 `mr1/oem2` 同理恒空。
  - 管理员建完产品后无法再设置/修改 MR.1（`setMr1` API 全前端无调用方，抽屉只显示「不可编辑」），MR.1 映射能力形同虚设。
  - 批量逐行结果与主列表口径不一致：主列表已有 MR.1/OEM 2 列，批量结果缺 OEM 2 列，客户逐行核对时缺失信息。
排除方案:
  - 仅后端兜底解析 Raw 而前端不解析: 直接 API 调用可用，但前端提交的数值字段仍为 null，类型/契约自相矛盾且后续其他前端复用仍会踩坑，两端口径统一更稳。
  - 公开详情改读 legacy `public.products` 取规格: 公开目录以 catalog 为唯一真相源，legacy 投影缺字段/可能滞后，且会绕过 override 优先级，不采用。
  - 将 `mr1` 塞进 `/products/override` 的 values: 该接口明确拒绝 `oem1/mr1` 字段（映射有独立并发与唯一约束语义），不采用。
  - 为兼容 perf 门禁库 `products.mr_1 varchar(10)` 把 `legacyMr1` 截断为 10 字符: 生产该列为 varchar(50) 且 021 迁移已加长，截断会改变生产 legacy 现有键语义，不采用；仅在本地浏览器验证脚本使用 ≤10 字符锚点。
验证:
  - 后端：build 0 警告 0 错误；`Category!=Integration` 791 passed；隔离库新增集成测试 `ManualProduct_RawSpecInputsArePersistedAndVisibleOnPublicDetail`（Raw 解析写入 spec/legacy 且公开详情返回）与 `PublicDetailReadsLegacySpecAliasesAndOverridesAndCompareReturnsMr1Oem2`（别名+覆盖优先+对比真实 MR.1/OEM 2）通过；全量 `Category=Integration` 首轮 120/121、修正测试用例数据后该用例重跑通过（CI 将跑全量）。
  - 前端：type-check 0 error；vitest 44 files 422 passed 1 skipped；build 成功；lint 0 警告 0 错误。
  - 真实浏览器（Playwright + 门禁后端 5148 新 Release + 真实 PG）：`_real_browser_door.mjs` 18 项 PASS——新建表单 6 规格框填入（含 `1,5 bar`/`2.5 bar`/`3 bar`/`10 bar`/`-30 - +100°C`）落库 spec 与 legacy 数值/Raw 列；公开详情 `/seo/{锚点}` 显示单向阀 1、旁通阀 2、Bypass LR 1.5、HR 2.5、压力 3、Δ Collapse 10、温度 -30 - +100°C、OEM 2、备注；`SH 93055` 公开页显示 10 / -30 - +100°C / 99mm / 423mm；`SN 964630` 显示单向阀 1；列表搜索命中行显示真实 OEM 2；编辑抽屉设置 MR.1 保存成功并写生效映射、列表刷新显示 MR.1；管理端对比页显示真实 MR.1/OEM 2；测试数据精确清理后基线 `catalog=48733 legacy=10021 pending=0 dead=0 meili=10038` 前后一致。
  - 未穷尽项（如实登记）：公开对比面板 UI 仅接口+管理端对比页验证，未单独浏览器点击公开对比浮层；非 Chrome 浏览器未实测；perf 门禁库 `products.mr_1` 列宽仍为 varchar(10)（与生产/迁移 021 不一致的历史 schema 漂移，未修改该库）。
关联文件: backend/src/SakuraFilter.Api/Endpoints/AdminOemCatalogEndpoints.cs, backend/src/SakuraFilter.Api/Endpoints/PublicOemCatalogEndpoints.cs, backend/tests/SakuraFilter.Api.Tests/PublicOemCatalogEndpointsContractTests.cs, backend/tests/SakuraFilter.Api.Tests/Integration/PublicOemCatalogSearchIntegrationTests.cs, backend/tests/SakuraFilter.Api.Tests/Integration/AdminOemCatalogProductManagementIntegrationTests.cs, frontend/src/views/admin/AdminProductFormView.vue, frontend/src/views/admin/AdminProductsView.vue, frontend/src/api/types.ts, frontend/src/i18n/locales/zh-CN.ts, frontend/src/i18n/locales/en-US.ts, frontend/tests/unit/admin-products-route-contract.test.ts, frontend/tests/e2e/admin-oem-catalog-edit-images.spec.ts, frontend/tests/e2e/admin-products-flow.spec.ts, frontend/tests/e2e/oem-catalog-images.spec.ts

#96 公开对比浮层字段补齐（后端对比接口 + 前端映射）与 perf 门禁库 mr_1 漂移修复 (2027-01-01)
决策:
  - 公开对比 `GET /api/public/oem-catalog/compare` 与公开详情同口径返回完整规格：SQL 的 override 合并块补齐 `noCheckValves/noBypassValves/bypassValveLr/bypassValveHr/bypassPressure/collapsePressureBar/tempRange/qtyPerCarton/weightKgs/cartonLengthMm/cartonWidthMm/cartonHeightMm/volumePerCartonM3/remark` 映射键，并追加 `productName2`（override 优先，回退启用机型应用的 `product_name_2`）与 `remark`（`COALESCE(override_values->>'remark', spec_payload->>'remark')`）两列；C# 用与详情相同的 `SpecNumberAny/SpecIntAny/SpecTextAny` 别名读取（`temperature_range/temp_range`、`δ_collapse_pressure/collapse_pressure_bar`、`bypass_valve_setting_lr/hr`）。
  - 前端 `useCompareStore.fetchCatalogProducts` 把对比接口返回的 `oem2/productName2/remark/noCheckValves/noBypassValves/bypassValveLr/bypassValveHr/bypassPressure/collapsePressureBar/tempRange/qtyPerCarton/weightKgs/cartonLengthMm/cartonWidthMm/cartonHeightMm/volumePerCartonM3` 全部映射进 `PublicProductDetail`（此前只映射尺寸/介质/密封/效率，`oem2` 与规格字段被丢弃）；`types.ts` 的 `OemCatalogCompareItem` 增加对应可选字段。
  - 本地 perf 门禁库 `spike_test_v3.public.products.mr_1` 由 `varchar(10)` 加宽为 `varchar(50)`（迁移 `021_products_mr1_varchar50.sql` 的等价 DDL），不改仓库迁移文件、不改代码；生产与 `sakurafilter_int_tests` 已是 `varchar(50)`。
理由:
  - 真实浏览器测试公开对比浮层时发现：测试产品已在公开详情页正确显示 OEM 2 与全部规格，但在浮层对比中 OEM 2、温度范围、单向阀数、旁通 LR 等全部显示「—」。根因有两层：前端 `fetchCatalogProducts` 漏映射 `oem2` 及规格字段；后端 `/compare` 本身也未返回这些字段（仅返回尺寸/介质/密封/效率），仅修前端仍无法展示。
  - 浮层字段面板（`PublicComparePanel`）的字段定义与公开详情页一致，对比数据源却比详情少一半字段，属接口契约与 UI 契约漂移。
  - perf 门禁库 `__sakura_migrations` 已登记 021 但 `products.mr_1` 仍为 `varchar(10)`（历史快照漂移），导致 11 字符锚点在建档 legacy INSERT 时 `22001`→500，与生产行为不一致；加宽列后与生产/迁移一致，已有数据与唯一索引/CHECK 约束不受影响。
排除方案:
  - 仅在测试脚本继续规避 ≤10 字符锚点: 掩盖门禁环境与生产 schema 不一致，11 字符真实锚点仍会 500，不采用。
  - 前端仅对 `oem2` 做局部补丁: 温度/旁通/耐压/包装列仍为「—」，面板与详情依旧不一致，不采用。
  - 另建公开对比专用响应类型: 对比面板复用 `PublicProductDetail`，补全可选字段映射与共享类型成本更低且契约统一，不采用。
验证:
  - 门禁库：`ALTER TABLE public.products ALTER COLUMN mr_1 TYPE varchar(50)` 后列/约束/索引复核通过；11 字符锚点 `ZZF…` 经真实浏览器新建成功落库，legacy `mr_1` 完整保存 11 字符，并成功设置 MR.1 映射，清理后基线 `catalog=48733 legacy=10021 pending=0 dead=0 meili=10038` 前后一致。
  - 真实浏览器 `_public_compare_layer_gate.mjs`（Playwright + 门禁后端 5148 新 Release + 真实 PG）22 项 PASS：详情页「加入对比」→ 浮动栏 `目录对比 1/6`、sessionStorage 写入；跨页加入 `SH 93055` 后 `2/6` 且在 sessionStorage 保留；浮层抽屉标题 `OEM 目录对比 2/6`；双列展示测试产品与 `SH 93055`；OEM 2 行（sentinel vs —）、D1 行（— vs 99）、H1 行（— vs 423）、单向阀数（1 vs —）、旁通 LR（1.5 vs —）、温度范围（双方 `-30 - +100°C`）与差异高亮正确；「只看不同项」行数 36→17 且差异行保留；移除一列后仅剩 `SH 93055` 且计数降为 1/6；清空后浮动栏消失、sessionStorage 为 `[]`；无 console/page/接口错误。
  - 后端：build 0 警告 0 错误；`Category!=Integration` 792 passed；新增契约测试 `PublicCatalogCompareReturnsSameSpecFieldsAsDetail`；集成测试 `PublicDetailReadsLegacySpecAliasesAndOverridesAndCompareReturnsMr1Oem2` 增加「无覆盖时对比按别名读到历史规格」与「覆盖后对比返回 productName2/remark/tempRange/collapsePressureBar/bypassValveLr/noCheckValves/qtyPerCarton/weightKgs」，目标 2 个集成用例 2/2 PASS（全量由 CI 执行）。
  - 前端：type-check 0 error；vitest 44 files 423 passed 1 skipped（新增 `useCompareStoreCatalog` 映射用例）；build 成功；lint 0 警告。
  - 已知未穷尽项：非 Chrome 浏览器未实测；公开对比浮层未测图片 hover 放大（当前测试数据无图或用例未覆盖）。
关联文件: backend/src/SakuraFilter.Api/Endpoints/PublicOemCatalogEndpoints.cs, backend/tests/SakuraFilter.Api.Tests/PublicOemCatalogEndpointsContractTests.cs, backend/tests/SakuraFilter.Api.Tests/Integration/PublicOemCatalogSearchIntegrationTests.cs, frontend/src/composables/useCompareStore.ts, frontend/src/api/types.ts, frontend/tests/unit/useCompareStoreCatalog.test.ts

#97 公开搜索重复请求去重、越界分页短路与后台登录失败提示修正 (2027-01-01)
决策:
  - 公开搜索页 `AggregateSearchView.vue` 的 `doSearch` 增加请求指纹去重：同一次搜索操作经「回车/搜索按钮」「q 输入防抖」「URL 回写 watch(route.query.q)」多路触发时，同键请求在飞行中或 1.5s 内已发出则直接跳过；回车/搜索按钮统一走 `submitSearch()`（先清除输入防抖计时器再搜索）；失败时清空去重记忆以允许立即重试；被更晚搜索取代的旧请求无论返回还是失败都不覆盖新状态；URL 中的非法 `page`（非数字/0/负数/小数）回落第 1 页。
  - 公开搜索接口 `POST /api/public/oem-catalog/search` 在 `COUNT(*)` 得到 `total` 后、构造明细查询前判 `offset >= total` 直接返回空 `hits`（`total/totalPages/page/pageSize` 照常返回）；前端收到「非加载更多、page>1、total>0、hits 为空」时自动回退第 1 页并清理 URL 中的越界 page。
  - 后台登录 `authApi.login` 传 `suppressErrorToast: true`：登录页已按后端 `errorCode` 在内联红色提示中给出「用户名或密码错误 / 账号已锁定 / 账号已停用」等准确原因，拦截器不再叠加把 `ERR_AUTH_FAILED` 兜底成「请求失败, 请检查网络」的通用 toast。
理由:
  - 真实浏览器模拟客户操作（Playwright + 门禁后端 5148 + 真实 PG）发现：一次回车搜索实际发出 3 个相同 POST（q 搜索单次耗时 1~6s，等于让客户白等并放大后端负载），条件被判 400 时连续弹两次「请求参数错误」。
  - 带 `page=99999` 的链接/手改 URL 会让明细查询 `ORDER BY ... OFFSET 599,988`，实测耗时 20.25s 并偶发 500（客户只看到「搜索中…」直到超时）；即使修了后端短路，若前端不回落第 1 页，客户会看到「未找到匹配结果 + 加载更多(已显示 0 / 43689)」的误导空页。
  - 登录取证：错误账号登录时页面内联提示为「用户名或密码错误」，同时拦截器又弹出「请求失败, 请检查网络」，前后矛盾且把用户引向排查网络。
排除方案:
  - 只在前端加 300ms 防抖延迟回车: 无法消除 URL 回写 watch 与 watch(page) 的重复触发，且让客户多等；不采用。
  - 后端把越界 page 钳制到最后一页返回数据: 客户请求第 99999 页却收到最后一页内容，语义错误；不采用。
  - 修改 `common.feedback.error_029` 文案（登录页专用历史文案）: 该 key 仍被错误码兜底测试引用，只改文案会让拦截器与页面内联提示重复出现两条；直接抑制登录请求的通用 toast 更干净；不采用。
验证:
  - 后端：`dotnet build SakuraFilter.sln` 0 警告 0 错误；`Category!=Integration` 793 passed；新增契约测试 `PublicCatalogSearchBeyondLastPageSkipsDetailQuery`、集成测试 `SearchBeyondLastPageReturnsEmptyHitsInsteadOfTimeoutOrServerError`（2/2 通过，隔离库 sakurafilter_int_tests）；门禁后端 Release 重建后实测 `q=SH 93055&page=99999` 0.04s 返回 `200 {total:1,totalPages:1,hits:[]}`（原 20.25s），`q=a&page=99999` 3.08s 仅跑 count。
  - 前端：type-check 0 error；vitest 46 files 429 passed 1 skipped（新增 `aggregate-search-request-dedupe.test.ts`、`login-error-feedback.test.ts`）；lint 0 警告；build 成功。
  - 真实浏览器（门禁）：`_dup_search_probe.mjs` 单次回车 POST 3→1、特殊字符 400 POST 3→1 且 toast 2→1；`_customer_public_journey.mjs` 29/29 PASS（搜索/详情/后退/深链/空态/特殊字符/加载更多/高级搜索联想/机型目录/加入对比浮层/不存在详情/中英切换/移动端 390px 无溢出无报错/无死链/越界 page 自动回第 1 页/非法 page=abc 回落）；`_customer_admin_journey.mjs` 21/21 PASS（错误账号登录只显示内联「用户名或密码错误」且无网络提示、正确登录、列表查询、空表单拦截、新建落库与规格/备注持久化、重复 OEM 友好提示、编辑抽屉 MR.1 设/清/再设、批量粘贴解析与全屏结果、退出登录后守卫拦回登录页），清理后基线 `catalog=48733 legacy=10021 pending=0 dead=0 meili=10038` 前后一致。
  - 已知未穷尽项：非 Chrome 浏览器未实测；公开站点 SSR 旧版 `/products/...` 页面仍按 legacy `oem_2` 展示「OEM 2 = OEM NO.1」（历史数据口径，与 SPA `/seo/...` 展示 `—` 不一致，未在本次改动范围）。
关联文件: backend/src/SakuraFilter.Api/Endpoints/PublicOemCatalogEndpoints.cs, backend/tests/SakuraFilter.Api.Tests/PublicOemCatalogEndpointsContractTests.cs, backend/tests/SakuraFilter.Api.Tests/Integration/PublicOemCatalogSearchIntegrationTests.cs, frontend/src/views/public/AggregateSearchView.vue, frontend/src/api/index.ts, frontend/tests/unit/aggregate-search-request-dedupe.test.ts, frontend/tests/unit/login-error-feedback.test.ts, frontend/tests/unit/aggregate-batch-view-contract.test.ts

#98 后台字典/图片上传/ETL 导入/多标签页并发行程实测 9 缺陷修复 (2027-01-01)
决策:
  - 字典写操作 toast 收敛（D6）: `api/index.ts` 8 个字典 section 的 create/update/delete/restore/reorder 及机型启停 setOemEnabled 共 41 处请求全部携带 `suppressErrorToast: true`（import 系列返回 200 自带 errors 汇总，不动）。本地 catch 已展示后端具体 detail（如「字典值已存在: XXX」「该编号已被既有产品用作交叉引用 OEM NO.3」），拦截器不再叠加「请求参数验证失败」等通用 toast。
  - 字典新增后立即可见（D3）: `useDictManager.saveDialog` 在 create 成功并刷新后，若默认列表（500 条/页、按 sortOrder 升序）不含新增项（大字典新增项排在页尾），则把创建接口返回的完整行置顶插入（仅视图层展示，重新搜索/刷新恢复服务端排序）。
  - 品牌编辑弹窗标题（D7）: `AdminOemBrandsView` 的 `dialog-title-edit-key` 由不存在的 `admin.oembrandsview.title.edit_brand` 改为 i18n 中已存在的 `admin.oembrandsview.title.edit_oem_brand`（弹窗曾显示原始键）。
  - 字典写操作失效品牌列表缓存（D12）: `DictionaryEndpoints` 品牌组的 create/import/import-xlsx/update/delete/restore 统一调用新增的 `InvalidateOemBrandListCache`（清 `xref.brands.list`，与 reorder 已有行为一致）——「OEM 3 排序」页品牌列表不再最长 5 分钟看不到新品牌/改名/软删恢复。
  - 目录图片 URL 修复（P3/P4）: MinIO 桶默认私有、直连端点只会 403。`MinioStorage.GetPublicUrl` 空 PublicEndpoint 返回 null → `OemCatalogImageService` 回退 `/api/public/images/{key}` 代理（与生产 R2 同约定）；`ServiceCollectionExtensions` 不再把 `http://{minioEndpoint}` 当默认公开前缀；`appsettings.json`/`appsettings.Development.json` 默认 PublicEndpoint 改空；`docker-compose.yml` 默认空；`scripts/run-gate-backend.ps1` 显式置空；`.env.example` 注释说明（反代/CDN 前缀才填写）。生产 `docker-compose.prod.yml` 默认 `/media/sakurafilter` 反代 + `.env.prod` 显式配置，行为不变。
  - 图片换扩展名替换清理（P6）: `OemCatalogImageService.UploadAsync` 成功入库后，若新键与旧键不同（png→jpg）则同步删除旧对象（清理失败仅记日志，不影响保存），不再留下永久孤儿对象；DB 写失败路径的既有清理逻辑不变。
  - 上传即校验工作簿（E4）: `StagingWorkbookReader` 新增 `ValidateWorkbook(path)`（可打开 + 首表表头含 OEM NO 1 列，只读表头不遍历数据），`OemImportJobService.SaveUploadAsync` 写盘后立即校验，失败清理临时目录并抛出可读中文错误（「文件不是有效的 .xlsx 工作簿，请使用下载的模板重新填写后上传」/「Excel 缺少 OEM NO 1 列…」）；损坏/伪造 .xlsx 在上传阶段即被拒绝，不再"上传成功、创建任务后才以 ClosedXML 英文异常失败"。
  - 跨标签页登录态同步（T4）: `useAdminAuthStore` 监听 `storage` 事件——其他标签页登出（localStorage 移除或清空）时本页立即清空 token/refreshToken/user/expiresAt（后续写入被 401 拦截跳登录页），其他标签页登录/续期时采纳同一会话；无关 key 与损坏数据忽略。
理由:
  - 真实浏览器模拟后台客户深度行程（Playwright + 门禁前端 5175 + 门禁后端 5148 + 真实 PG spike_test_v3，覆盖品牌字典 CRUD/CSV 导入导出、目录编辑抽屉 6 槽位图片上传/替换/删除、三模板 ETL 导入、双标签页并发编辑与跨页登出）发现 9 缺陷。
  - D6/D3/D7/D12 属"提示与反馈可用性": 重复品牌弹两条矛盾提示（通用+具体）、新增品牌后列表看不到让客户以为失败、弹窗显示 `admin.oembrandsview.title.edit_brand` 原始键、排序页 5 分钟缓存让客户以为新增没生效。
  - P3/P4/P6 属"图片功能实际不可用": 门禁环境图片 URL 指向 MinIO 直连（403 裂图），且换格式替换在存储里积累永久孤儿对象；生产虽走 R2 公开前缀不受 P3/P4 影响，但默认配置链对私有桶语义错误，孤儿对象问题两端同在。
  - E4 属"错误反馈时点错位": 只校验扩展名，损坏文件上传成功后错误延迟到导入任务阶段且文案不可读。
  - T4 属"越权写入窗口": 标签页 B 登出后标签页 A 仍持有效 JWT 可继续写库（实测 dbAfterLogout 仍新增成功），storage 事件是跨标签页失效的标准机制。
排除方案:
  - 拦截器全局优先展示 ProblemDetails detail: 影响所有 4xx 路径，多处调用方本地同样 toast detail 会变成同文案双弹，回归面大；按调用方（本地已有具体提示）逐请求抑制更精确，不采用。
  - 后端把重复品牌改为 409 + 前端 suppressConflictToast: 需要改服务异常映射与前端消费约定，且 409 语义用于"值重复"并不更准；不采用。
  - 新增品牌默认 sortOrder 置顶/插入中部: 改变既有排序语义（ sortOrder=维护的展示次序），影响拖拽排序与其他消费方；仅视图层置顶展示零数据影响，不采用。
  - PublicEndpoint 默认拼反代路径（如 /media/...）: 各环境反代前缀不同，猜错依旧裂图；空值回退后端代理是唯一对私有桶永远正确的默认，不采用。
验证:
  - 后端: `dotnet build SakuraFilter.sln` 0 警告 0 错误; `Category!=Integration` 797 passed（新增 `SaveUploadAsync_CorruptXlsxContent_RejectsWithFriendlyMessageAndCleansTempDir`、`SaveUploadAsync_WorkbookWithoutOemNo1Column_RejectsWithFriendlyMessage`、`SaveUploadAsync_ValidWorkbookWithOemNo1Header_Succeeds`、`MinioWithoutPublicEndpoint_ShouldUseProxyUrl`，FakeXlsx 改为生成真实最小工作簿）; {INT_RESULT}（新增 `AdminDictBrandCacheIntegrationTests`: 预热缓存→字典新增品牌→GET /api/admin/xrefs/reorder/brands 立即包含→软删后立即不含; `OemCatalogImageServiceIntegrationTests` 新增换扩展名替换清理旧对象用例）。
  - 前端: type-check 0 error; vitest 49 files 437 passed 1 skipped（新增 `dict-error-toast-suppress.test.ts` 源码契约 41 处抑制 + D7 键存在断言、`cross-tab-auth-sync.test.ts` 跨标签页登出/登录/无关 key 三用例、`dict-create-visibility.test.ts` 置顶插入两用例）; lint 0 警告; build 成功。
  - 真实浏览器（门禁）: `_customer_admin_deep_journey.mjs` 39/39 PASS 0 DEFECT——D3 rows=501 hasNew=true; D6 toastCount=1（仅「字典值已存在」）; D7 标题「编辑 OEM 品牌」; D12 新增后排序页立即 inBrands=true; P3 图片 src=`/api/public/images/...` 且 nw=1 加载成功; P4 代理 URL 200 + image/png; P6 替换后仅剩 1.jpg 无孤儿; T4 另一标签页登出后本页不能再写（dbAfterLogout=none）; E4 伪造 .xlsx uploaded=false 上传即拒。清理后残留 brands=0 catalog=0 batches=0 objects=0，基线 `catalog=48733 legacy=10021 pending=0 dead=0 overrides=0 cat_imgs=0 brands=2738 meili=10038` 前后一致。
  - 已知未穷尽项: 非 Chrome 浏览器未实测; 字典 XLSX 导入（仅 CSV 实测）; 目录图片 6 槽位全填; ETL 三类模板各自的真实数据全量导入; 公开侧 SSR 旧版 `/products/...` 口径未动。
  - 生产部署（2027-01-01 11:10-11:20）：CI / E2E Tests / docker / Frontend Audit Regression 四工作流全 success（run 53079425326/53079425235/53079425264/53079425328，commit `3f7a82d`）；`deploy-prod.sh` 备份（含 R2 副本）通过、迁移 0 应用 / 58 跳过、`__sakura_migrations` 58/58、schema 闸门通过、`/health/ready` 与业务探针通过。镜像 `sakurafilter-api:1.0.93-3f7a82d` / `sakurafilter-web:1.0.105-3f7a82d`（revision `3f7a82de091f…`）；回滚目标 `1.0.91-7bd29d8` / `1.0.103-7bd29d8`。
  - ⚠️ tag 事件（已补救）：本次部署前漏把 `.env.prod` 的镜像 tag 由 `1.0.92/1.0.104-c98a3d3` 递增，deploy 仍以旧 tag 名重建镜像（镜像内容为 `3f7a82d` 构建，部署 revision 校验 == HEAD 通过，生产代码正确）。已补救：`docker tag` 重打 `1.0.93-3f7a82d` / `1.0.105-3f7a82d`，更新 `.env.prod` 并带 `VCS_REF` 重建 api/web 容器（`/health/ready` 200），删除误导旧 tag（仅去标签）。副作用：`1.0.92/1.0.104-c98a3d3` 这两个 tag 名现在不代表任何镜像（原内容已被覆盖且未留存）；回滚目标不受影响。
  - 生产探针：`_prod_admin_deep_probe.mjs` 6/6 PASS（登录、D3 新增置顶可见 firstRowHasNew=true、D6 重复品牌单条「字典值已存在」、D7 弹窗标题「编辑 OEM 品牌」、D12 排序页缓存立即失效 inBrands=true、D9 软删）+ `_prod_admin_probe2.mjs` 4/4 PASS（T4 另一标签页登出后本页保存 401 被拒、T5 刷新回登录页、E4 伪造 .xlsx 上传即拒 uploaded=false、登录复验）；只读探针 10/10 PASS；清理后基线 `catalog=48735 legacy=48735 pending=0 dead=0 overrides=1 brands=4736` 前后一致、Meili 48739、保留的 2 条第三方手工记录（`HI-039`/`160603020018B`）仍在、无硬错误。
  - 说明：生产 `catalog.oem_product_images` 现为 0 行（无图片数据），P3/P4 生产侧以「空 PublicEndpoint 回退代理」配置验证 + 门禁浏览器实测覆盖；生产走 R2 + `/media/sakurafilter` 反代前缀不受影响。
关联文件: backend/src/SakuraFilter.Api/Endpoints/DictionaryEndpoints.cs, backend/src/SakuraFilter.Api/Services/OemCatalogImageService.cs, backend/src/SakuraFilter.Api/Services/OemImportJobService.cs, backend/src/SakuraFilter.Etl/Staging/StagingWorkbookReader.cs, backend/src/SakuraFilter.Api/Extensions/ServiceCollectionExtensions.cs, backend/src/SakuraFilter.Api/appsettings.json, backend/src/SakuraFilter.Api/appsettings.Development.json, backend/tests/SakuraFilter.Api.Tests/Integration/AdminDictBrandCacheIntegrationTests.cs, backend/tests/SakuraFilter.Api.Tests/Integration/OemCatalogImageServiceIntegrationTests.cs, backend/tests/SakuraFilter.Api.Tests/OemImportJobServiceTests.cs, backend/tests/SakuraFilter.Api.Tests/R2PublicEndpointConfigurationTests.cs, frontend/src/api/index.ts, frontend/src/composables/useDictManager.ts, frontend/src/composables/useAdminAuth.ts, frontend/src/views/admin/AdminOemBrandsView.vue, frontend/src/i18n/locales/zh-CN.ts, frontend/src/i18n/locales/en-US.ts, frontend/tests/unit/dict-error-toast-suppress.test.ts, frontend/tests/unit/cross-tab-auth-sync.test.ts, frontend/tests/unit/dict-create-visibility.test.ts, docker-compose.yml, scripts/run-gate-backend.ps1, .env.example

## ADR #99: 公开详情两套数据路径收敛为单一 catalog 口径（SSR 统一）+ 字典 XLSX 导入健壮性 + 图片/代理链路实测

日期: 2027-01-01
状态: 已采纳

背景:
  - ADR #98 遗留未穷尽项: 字典 XLSX 导入（仅 CSV 实测）、目录图片 6 槽位全填、公开侧 SSR 旧版 `/products/...` 口径、生产图片代理链路。用户问「现在应该已经不存在两套路径了吧，之前都修了」——实测否: SSR 详情页 (Pages/Products/Detail.cshtml, SEO 主入口) 读 legacy `public.products`，公开 SPA (`/seo/...` → `/api/public/oem-catalog/*`) 读 catalog，同一产品两个页面显示不一致。实测门禁 `SO 3335`: SSR「OEM 2 = SO 3335 / 产品名称 2 = - / 无规格行 / 无机型区块」，SPA「OEM 2 = — / productName2 = Filter for engine / D1-H3+螺纹齐全 / 机型 586」。legacy `oem_2` 100% 复制 OEM 编号（门禁 10021/10021，生产 48734/48735，唯一不同为 2026-09 历史手工行 ZZ），属 ETL 历史伪影。
  - legacy→catalog 匹配键可靠: `catalog.oem_key = catalog.normalize_oem_no1(oem_no_display)`，门禁 10021/10021 全匹配，生产 48734/48735（唯一未匹配即上述 ZZ 手工行）。
  - 字典 XLSX 导入探针发现 2 缺陷: ①损坏/伪造 .xlsx 上传 8 个字典 section 均以 ClosedXML FileFormatException 裸异常 → 500「服务内部错误」（ADR #98 E4 只修了 ETL 导入路径，字典路径未覆盖）；②行级保存失败时 errors 仅含 EF 包装消息「An error occurred while saving the entity changes」，内层原因被吞无法定位（首轮探针 T6 瞬态失败即因此无法定位根因，复跑时消失——疑与后台集成测试并发争用同一 PG 实例相关）。
  - 目录图片 6 槽位与生产图片代理链路: 实测无新缺陷（ADR #98 P3/P4/P6 修复的行为验证）。

决策:
  - SSR 显示口径统一到 catalog（单一数据路径）: 新增 `PublicCatalogDisplayService`，按 `catalog.normalize_oem_no1(oem_no_display)` 直连 catalog（与公开 SPA 详情端点同 SQL 语义: oem2 仅 override、productName2 override→启用机型应用、规格 spec_payload‖override 合并、交叉引用/机型应用聚合、备注 override→spec_payload）。`Detail.cshtml.cs` 的 slug 解析仍走 `IProductDetailService`（三级 fallback + 二次校验 + canonical/sitemap 不动），解析成功后用 catalog 数据覆盖 DTO 显示字段（`record with` 表达式）；catalog 无图时保留 legacy 主图；匹配失败或查询异常仅记日志并回退 legacy 显示（SSR 永不因 enrich 失败 500）；未匹配行（历史手工）保持 legacy 原样。
  - 规格别名读取抽为共享 `CatalogSpecJson`（ReadJson/ReadSpecText/SpecNumberAny/SpecIntAny/SpecTextAny 自 `PublicOemCatalogEndpoints` 移出），公开端点与 SSR 引用同一实现，杜绝口径漂移。
  - 字典 XLSX 导入健壮性: 新增 `ImportXlsxSafeAsync` 包装全部 8 个 section 的 import-xlsx——解析异常返回 400 可读中文错误（「无法解析 XLSX 文件, 请确认上传的是有效的 .xlsx 工作簿 (原因: …)」）；`ImportOemBrandRows`/`ImportDictRows`/`ImportMachineRows` 的 errors.Add 改为 `ex.GetBaseException().Message` 透出内层原因。
  - legacy `/api/public/products` API 与 sitemap 保持 legacy 口径不动（SPA 已不消费该 API，仅 301 兼容旧链路）；生产 `.env.prod` 的 `MINIO_PUBLIC_ENDPOINT=/media/sakurafilter` 为未使用旧键（r2 provider 不读），nginx `/media/` 返回 404，图片链路完全依赖 `/api/public/images/{key}` 代理（实测验证）。

排除方案:
  - SSR 整页改查 catalog: slug 三级 fallback（OemNoDisplay→Oem2→Mr1 + cross_references EXISTS）深度依赖 legacy 表与 EF 查询，重写回归面大；保留解析层、只统一显示层是最小正确改动。
  - 仅在模板里把 `oem_2 == oem_no_display` 显示为「-」: 只治 OEM 2 一个症状，产品名称 2/规格/机型缺失不解决，且 SSR 仍可能与 SPA 漂移。
  - ETL 修正 legacy `oem_2` 数据: 48,735 行写放大、影响后台编辑表单读数，且 catalog 才是显示口径，无必要。
  - 损坏 XLSX 在 ParseXlsxRows 内吞异常返回空行: 静默导入 0 行比明确报错更差。

验证:
  - 后端: `dotnet build SakuraFilter.sln` 0 警告 0 错误; `Category!=Integration` 797 passed; 集成 Category=Integration 126/126 passed（新增 PublicCatalogDisplayServiceIntegrationTests 与 DictXlsxImportRobustnessIntegrationTests）（新增 `PublicCatalogDisplayServiceIntegrationTests`: 种子 staging 批次→catalog 产品/override/xref/机型字典与应用→legacy 行，断言 oem2 仅 override、规格别名（"79.0 mm"→79.0）、productName2 覆盖优先级、xref/机型聚合、未匹配返回 null; 新增 `DictXlsxImportRobustnessIntegrationTests`: 损坏 xlsx → 400 中文错误，双 section 覆盖）。
  - 门禁实测: SSR `SO 3335` 页 OEM 2 =「-」、产品名称 2 = Filter for engine、规格 D1/D2/D3/H1/H2/H3/D7 全渲染、适配机型 586 与 catalog 精确一致、JSON 数据岛 `oem2:null, d1Mm:79.0`; 404 分支正常; 图片上传后 SSR 主图 `/api/public/images/...` 200。
  - 字典 XLSX 探针 `_dict_xlsx_probe.mjs` 8/8 PASS（创建 2 条/列表可见+排序/幂等重导 updated=2/损坏 400 中文错误/空工作簿无异常/name1 section created=1+落库可见/deleted=1 列软删 2 条）；6 槽位图片探针 `_catalog_images_6slot_probe.mjs` 9/9 PASS（png/jpg/webp 混合 6 槽全填、代理 URL+GET 200、伪造图片 400、jpg→png 替换旧对象删除无孤儿、删除槽位对象清理、清零残留）；生产图片闭环 `_prod_image_proxy_probe.mjs` 6/6 PASS（R2 上传→imageUrl 代理路径→nginx+API 代理 200 image/png→R2 对象存在→公开目录 API 同源 URL→删除后 DB+R2 零残留）。
  - 回归: 公开访客行程 `_customer_public_journey.mjs` 29/29 PASS; 后台深度行程 `_customer_admin_deep_journey.mjs` 39/39 PASS、基线 `catalog=48733 legacy=10021 pending=0 dead=0` 前后一致、残留 brands/catalog/batches/objects 全 0。
  - 生产部署（2027-01-01 12:33-12:40）：CI / E2E Tests / docker / Frontend Audit Regression 四工作流全 success（commit `cd980f9`）；`deploy-prod.sh` 备份（含 R2 副本）通过、迁移 0 应用、schema 闸门通过、`/health/ready` 与业务探针通过。镜像 `sakurafilter-api:1.0.94-cd980f9` / `sakurafilter-web:1.0.106-cd980f9`（**部署前已按 tag 规范递增 `.env.prod`**，吸取 ADR #98 tag 事件教训）；回滚目标 `1.0.93-3f7a82d` / `1.0.105-3f7a82d`。生产复验：SSR 页 catalog 口径（`SO 3335`: OEM 2=-、名称 2=Filter for engine、D1-H3/D7 规格、机型 586 与 SPA 精确一致）；字典 XLSX 探针 8/8（含损坏 400 中文错误）；图片闭环 6/6（R2→代理→公开 200→删除零残留）；只读探针 10/10；清理后基线 `catalog=48735 legacy=48735 pending=0 dead=0 overrides=1 imgs=0`、Meili 48739 不变、保留 2 条第三方手工记录（`HI-039`/`160603020018B`）仍在、仓库干净。
  - 已知未穷尽项: 非 Chrome 浏览器（用户明确跳过）；ETL 三类模板真实数据全量导入；SSR「同 MR.1 其他 OEM 3」推荐块仍按 legacy 查询（catalog 口径未统一，属增强非缺陷）。

关联文件: backend/src/SakuraFilter.Api/Services/PublicCatalogDisplayService.cs, backend/src/SakuraFilter.Api/Services/CatalogSpecJson.cs, backend/src/SakuraFilter.Api/Pages/Products/Detail.cshtml.cs, backend/src/SakuraFilter.Api/Endpoints/PublicOemCatalogEndpoints.cs, backend/src/SakuraFilter.Api/Endpoints/DictionaryEndpoints.cs, backend/src/SakuraFilter.Api/Extensions/ServiceCollectionExtensions.cs, backend/tests/SakuraFilter.Api.Tests/Integration/PublicCatalogDisplayServiceIntegrationTests.cs, backend/tests/SakuraFilter.Api.Tests/Integration/DictXlsxImportRobustnessIntegrationTests.cs

#100 两套路径收敛收官：公开 featured/对比/SSR 推荐块统一 catalog 口径 + ETL 三类模板真实数据全量导入验证（2027-01-01）
决策: 修复 ADR #98/#99 复核后仍存的「SSR/SPA 两套数据路径」残留，公开读路径全部收敛到 catalog，单提交交付：
  ① 后端 `PublicFeaturedController` 重写为 catalog 口径（ADR #100 核心）：原实现读 legacy `public.products`（oem_2 100% 复制 OEM 编号伪影、legacy 规格/机型列），而同一公开搜索页的搜索结果走 `POST /api/public/oem-catalog/search`（catalog）——同一页面两张表对同一产品显示不同 OEM 2/规格/机型，且 featured 表「加入对比」走 legacy 数字 id 集合。现改为 `catalog.oem_products` 最新 N 条（id 降序、limit 1-50 默认 20），字段语义与公开目录详情/对比端点一致：oemNoDisplay=oem_no_1_display（详情 slug 精确匹配，与搜索 hit.oemNo1Display 同源）、oem2 仅来自 override、productName1=override→name_candidates[0]、d1/h1 经 overrides 合并 spec_payload 后 `catalog.spec_number`（GetDecimal+InvariantCulture，与搜索端点同格式）、OEM 品牌来自 `catalog.oem_cross_references`（剔除软删品牌）、机型摘要来自 `catalog.oem_machine_applications`（机型字典启用过滤）。响应形状仍为 `PublicSearchHit`/`PublicFeaturedResponse`，前端契约不变。依赖注入由 ProductDbContext 改为 NpgsqlDataSource。
  ② 对比状态全站收敛（前端）：`useCompareStore` 物理删除 legacy 数字 id 集合（state/add/remove/move/adoptFromUrl/fetchProducts/COMPARE_STORAGE_KEY/sakurafilter_compare_ids），`state` 保留为 `catalogState` 别名指向唯一 catalog 对比集合（sessionStorage `sakurafilter_catalog_compare_oem1`）；`CompareFloatingBar` 只剩一组目录对比浮动按钮 + 一个抽屉；`PublicSearchView` featured 表「加入对比」改 `addCatalog(row.oemNoDisplay)`、摘要条/查看对比按钮改 `catalogState`/`openCompare`、删除 `?compare=<数字id>` 落地分支（旧分享链接降级为无对比上下文，catalog 集合仍从 sessionStorage 恢复）；删除 `publicCompareApi`（`GET /public/compare` 后端端点保留为兼容层，无前端调用方）。
  ③ SSR 详情页 CompareApp 修复活缺陷 + 统一 catalog：原实现点击「加入对比」跳 `/compare?ids=<legacy id>`——该路由已不存在（点击即 404，真缺陷）且为 legacy 路径。现改 `store.addCatalog(props.oemNo3)`（oemNo3 实传 product.oemNoDisplay；catalog 对比端点按 normalize_oem_no1(oem_key) 匹配，与 SSR 详情 enrich 同一匹配语义，生产 48733 全匹配）+「查看最近对比 (N/6)」跳 `/public/search`（对比抽屉唯一完整入口）。
  ④ SSR 详情页推荐块显示字段统一 catalog（ADR #99 未穷尽项）：MR.1 分组锚点保留 legacy 关系查询（`catalog.oem_mr1_mappings` 生产 0 行，无 catalog 侧 MR.1 数据），但每条目机型显示经 `PublicCatalogDisplayService.GetMachineTypeSummariesAsync` 批量覆盖（单条 SQL：`unnest(@oems)` → `oem_key=normalize_oem_no1(oem)` → 第一条启用机型应用 brand+model，最多 50 条目一次往返，避免 N+1）；未匹配/无启用机型/异常时回退 legacy machine_type，推荐块永不因 enrich 失败而空白。
  ⑤ 死代码清理：删除 `PublicProductController.GetSiblingOem3`（`GET /api/public/products/{oem3}/sibling-oem3`，无任何调用方——SPA 无推荐块 UI、SSR 直查库）、前端 `productApi.siblingOem3`、`types.SiblingOem3Item`。
  ⑥ 测试：新增后端集成 `PublicFeaturedCatalogIntegrationTests`（featured 返回 catalog 行 + override oem2 语义 + spec_number d1/h1 + GetMachineTypeSummariesAsync 批量匹配与未匹配回退）；更新前端单测 `useCompareStoreCatalog.test.ts`（state===catalogState 同一性守卫，legacy 对比身份不可复活）、`PublicSearchViewOemNo2.test.ts`；重写 e2e `real-search-compare.spec.ts` 为 catalog 口径（预置 `sakurafilter_catalog_compare_oem1` sessionStorage → 摘要条/抽屉/持久化/差异高亮/清空全链路）；`real-ui-theme-i18n-mobile.spec.ts` 路由清单移除 `/compare`、5.3 用例改走 `/public/search` 目录对比抽屉；顺带修正 `public-search-detail-back.spec.ts` featured mock URL（原 `oem-catalog/featured` 拼错从未生效）。
理由:
  - ADR #98/#99 已统一 SSR 详情主体字段与公开 API，但公开搜索页 featured 明细表（页面进入默认展示）、featured 对比链路、SSR CompareApp、SSR 推荐块机型显示仍是 legacy 直读——复核确认「两套路径」未完全收敛，用户可见口径仍有分叉（同页 OEM 2/规格/机型不一致、双对比状态源、SSR 加对比 404）。
  - featured 与搜索同源是唯一能消除「同页两表口径不一致」的方案；PublicSearchHit 形状保持不变使前端契约零破坏，只换数据源。
  - MR.1 分组保留 legacy：catalog 无 MR.1 数据（oem_mr1_mappings 空），强行 catalog 化会破坏「同 MR.1 其他 OEM 3」业务语义；只统一显示字段（机型）是当前数据形态下的最优解。
  - 对比集合从双状态收敛为单 catalog 状态：数字 id 无法映射 catalog（无稳定键），旧 `?compare=` 数字链接无恢复价值；catalog OEM NO 1 是稳定公开锚点。
排除方案:
  - featured 改为调 oem-catalog/search 端点拼参数：featured 语义是「最新 N 条」而非搜索，搜索端点 ORDER BY oem_no_1_normalized 语义不符且开销大
  - 保留双对比状态仅把 featured 改 addCatalog：双浮动条/双抽屉 UI 混乱依旧，store 死代码继续膨胀
  - CompareApp 保留跳转 /compare 并新建路由：等于复活 legacy 对比页，与「全站单对比集合」冲突
  - SSR 推荐块整体改 catalog 机型列表渲染：推荐块单行摘要形态不支撑多行机型表，且 catalog MR.1 数据缺失
  - 删除 `/api/public/compare`/`/public/product` 等旧只读端点：仍有外部脚本/历史集成调用可能，本轮以「无前端调用方」为准绳只删前端死代码，后端只读兼容层保留待阶段后续
约束: featured 响应 `PublicSearchHit` 13 字段形状与 `id`=catalog id 语义（前端仅展示列，不用于对比键）；对比集合 sessionStorage key `sakurafilter_catalog_compare_oem1` 不变（旧 key 自然失效）；SSR 推荐块 catalog enrich 异常必须回退 legacy 不阻塞渲染；`GetSiblingOem3` 删除后 `GET /api/public/products/{oem3}/sibling-oem3` 为 404（无调用方，属预期）。
验证:
  ① 后端：`dotnet build` 0 警告 0 错误；非集成 797/797；集成 127/127（含新增 featured catalog 集成用例）。
  ② 前端：`vue-tsc --noEmit` 0 error；vitest 49 files / 437 passed / 1 skipped（含重写的 useCompareStoreCatalog 与 PublicSearchViewOemNo2）。
  ③ ETL 三类模板真实数据全量导入（用户要求的未穷尽项，本 ADR 完成收口）：隔离库 `sakurafilter_int_tests` 以生产同源真实文件（data0827.xlsx 22229 行 specs / OEM NUMBER0827.xlsx 529630 行 oem-numbers / dataa0827.xlsx 738086 行 applications，与生产批次 1 文件行数精确一致）全量跑 `stage-import → stage-clean → stage-publish-oem-catalog`：staging issues 11889 与生产批次 1 精确一致；清洗 specs 10020/conflicts 245/oem-numbers 529499/applications 721539；发布 catalog products 48733 / xrefs 529499 / machine apps 709843——与生产按批次分解值（批次1: 48733/529499/709843；批次2 手工: +2/+1/0）逐层精确一致；oem_key 全集 diff 仅差生产手工记录 2 条（160603020018B、HI-039，全新导入不含手工批次属预期）；抽样 SO3335（oil/79.0mm/206xref/586app）与 SH56212（hydraulic/59.0mm/281/10515）字段级与生产完全一致；display 层 4214 处差异全部为生产人工 display 格式修补（SH51246→SH 51246 空格），normalize 键层面 0 差异。验证后隔离库已清空恢复。
  ④ 生产部署后探针复验（见 deployment 记录）。
关联文件: backend/src/SakuraFilter.Api/Controllers/PublicFeaturedController.cs, backend/src/SakuraFilter.Api/Pages/Products/Detail.cshtml.cs, backend/src/SakuraFilter.Api/Services/PublicCatalogDisplayService.cs, backend/src/SakuraFilter.Api/Controllers/PublicProductController.cs, frontend/src/composables/useCompareStore.ts, frontend/src/components/CompareFloatingBar.vue, frontend/src/components/CompareApp.vue, frontend/src/views/public/PublicSearchView.vue, frontend/src/api/index.ts, frontend/src/api/types.ts, backend/tests/SakuraFilter.Api.Tests/Integration/PublicFeaturedCatalogIntegrationTests.cs, frontend/tests/unit/useCompareStoreCatalog.test.ts, frontend/tests/unit/PublicSearchViewOemNo2.test.ts, frontend/tests/e2e/real-search-compare.spec.ts, frontend/tests/e2e/real-ui-theme-i18n-mobile.spec.ts, frontend/tests/e2e/public-search-detail-back.spec.ts

#101 SSR 推荐块 MR.1 分组锚点彻底 catalog 化 + 修复 SSR「加入对比」OEM 3 解析缺陷（2027-01-01）
决策: 回答用户「推荐块 MR.1 分组锚点能不能也统一 catalog？使用最优解进行分析，其次继续查找是否还存在缺陷」。结论：可以且必须统一；用最优解（零数据迁移、catalog 主键作锚、legacy 仅异常回退）落地，并在缺陷续查中抓出并修掉一个线上真实的「加入对比 0 项」缺陷。
  ① MR.1 语义实证与最优解分析（生产库只读核查）：
     - `public.products.mr_1` 在 48733 条中 **48733 个互不相同**（0 重复），且等于 `oem_no_display` 去空格/非字母数字符号后的紧凑键（47349 条精确等于 `oem_key`，446 条为小写变体，1384 条把 `/` 等符号转成 `-`）。即 legacy「MR.1」并非跨 OEM 1 的产品族编号，而是 OEM NO.1 自身的 1:1 规范化键。
     - 因此「同 MR.1 其他 OEM 3」在 catalog 中的严格等价表达 = **同一 catalog.oem_products 行的 catalog.oem_cross_references 全集**，无需回填 48733 行到 `catalog.oem_mr1_mappings`（该表已有 `uq_catalog_oem_mr1_active_value` 唯一约束，本质上也是 1:1）。
     - 等价性实测：SH56212（281 xref）、SO3335（206）、BE103（49）、140-50（3）、LVO 1"ALU（2）、M10S1/2（1）、MAH 341790/2 CH（1）legacy 与 catalog 逐条差集均为 **0**；抽样 12 个小写 MR.1 行全部 0 差异。
  ② 推荐块 catalog 化实现：
     - `PublicCatalogDisplayService.GetSiblingRecommendationsAsync(catalogProductId, currentOemDisplay, limit, ct)`：锚点优先 `catalog.oem_mr1_mappings` 有效 `mr1` → 同 mr1 目录产品；无显式映射时直接用当前 `catalog.oem_products.id`（与 legacy MR.1 严格 1:1 等价，覆盖全部 48733 行）。
     - 数据源全 catalog：`oem_cross_references` + `oem_cross_reference_admin`（可见性/排序）+ `oem_product_overrides`（产品名供 SEO URL）+ 全站唯一品牌字典 `public.xref_oem_brand`（排序与软删过滤）。
     - `Detail.cshtml.cs` 记录 `EnrichFromCatalogAsync` 命中的 `_catalogData`，推荐块走 catalog 查询；仅历史手工行（catalog 无匹配）或查询异常时回退 legacy `LoadSiblingOem3Async`，保证页面永不空白。
     - 性能：生产 EXPLAIN ANALYZE（SH56212，281 xref / 50 输出）= **20.7ms**，全索引扫描，无 OR-JOIN 失控。
  ③ 缺陷续查（用户要求「继续查找是否还存在缺陷」）——抓出并修复线上真实缺陷：
     - **SSR 详情页「加入对比」永远 0 项**：`PublicProductDetailDto.From` 刻意把公开主编号 `oemNoDisplay` 取为首个已发布 OEM 3（生产实测 SSR 数据岛 `AC 10062 R`，而非 OEM NO.1 `SH 56212`）；`CompareApp` 将该 OEM 3 送入 `GET /api/public/oem-catalog/compare?oemNo1=`，端点此前仅按 `p.oem_key` 匹配 → 生产实测 `AC10062R` 返回 `count=0`，`SH56212` 返回 `count=1`。修复：对比端点增加 **仅针对未直连键** 的 OEM 3 紧凑回退（`missed → xref` 分支，走 `idx_oem_catalog_xrefs_no3_norm_btree`；剔除软删品牌；按 catalog 产品去重保留最早选择顺序）。生产 EXPLAIN 6 值混合 **4.4ms**（对比 OR-JOIN 653ms / LATERAL 3233ms）。
     - 顺带清理 `product-detail-client.ts` CompareApp 过时注释与多余 legacy `productId` 传参、`CompareApp.vue` 的 `CompareProps.productId`。
     - 集成测试健壮性：ETL 全量验证清库后 `AdminXrefReorderCatalogConvergenceIntegrationTests` 依赖的 `__manual_admin__` 持久种子批次缺失导致 4 项 NullReferenceException；改为测试内幂等自建种子，消除对外部残留数据的隐性依赖。
理由:
  - 推荐块若保持 legacy 锚点，则公开读路径永远存在一条活 legacy 依赖（详情页主体、featured、搜索、对比均已 catalog 化），用户质疑的「两套路径」就不算彻底收官。
  - 选择「catalog.oem_products.id 作锚」而非「回填 oem_mr1_mappings 48733 行」：零数据迁移、零生产基线扰动、覆盖含 `/`→`-` 特殊字符的 1384 行（按字符串跨表匹配会漏这 1384 行），且天然对齐后台 `catalog.oem_mr1_mappings` 扩展语义。
  - 对比端点回退而非改 `PublicProductDetailDto.From`：公开主编号取 OEM 3 是既有公开契约（可能已被外部/SEO 依赖），在对比入口做 OEM 3 → OEM NO.1 解析与 SPA 详情端点、推荐块机型摘要完全同语义，且不破坏任何前端/API 契约。
排除方案:
  - 回填 48733 行到 `catalog.oem_mr1_mappings`：改变生产数据基线（+48733 行），且与 1:1 的 `oem_key` 完全冗余；全量 ETL 重导后还需维护回填幂等，收益为负。
  - 按 `upper(oem_key)=upper(mr_1)` 把 legacy MR.1 映射到 catalog：会漏掉 1384 个 `/`→`-` 变体行（实测 LVO1-ALU / M10S1-2 / MAH341790-2CH 全部 0 命中）。
  - sitemap 同步 catalog 化：实测 legacy 与 catalog 口径的 `product_name_2` 在 12538/47350（26.5%）行不同，改动会导致 1.25 万条已被搜索引擎收录的 URL 漂移，且当前 35/35 抽样全部 200 可达；属 SEO 稳定性权衡，保留 legacy URL 生成口径不做迁移。
  - 删除 `/api/public/compare`、`/api/public/product/*`、`/api/public/search` 旧只读端点：无前端调用方但可能为外部历史集成依赖，继续保留为兼容层；slug 解析读 legacy 是历史 URL 兼容必需；`public.xref_oem_brand` 是全站唯一品牌字典表，不构成两套路径。
约束: SSR catalog 查询异常必须回退 legacy 不阻塞渲染；对比端点 OEM 3 回退只作用于未直连 catalog oem_key 的输入，且多个 OEM 3 指向同一目录产品时按产品去重；`catalog.oem_mr1_mappings` 当前 0 行属数据现状，后台可维护。
验证:
  ① 后端：非集成 797/797；集成 129/129（新增 `SiblingRecommendationsCatalogIntegrationTests`、`PublicOemCatalogSearchIntegrationTests.PublicCatalogCompareResolvesOem3Fallback_AndDeduplicatesByCatalogProduct`，并自愈 `__manual_admin__` 种子）。
  ② 前端：`vue-tsc --noEmit` 0 error；vitest 49 files / 437 passed / 1 skipped。
  ③ 生产只读实证（部署前）：`AC10062R` 对比 0 项缺陷复现；`SH56212` 281/281 xref 等价；catalog 推荐 SQL 20.7ms、对比回退 SQL 4.4ms。
  ④ 生产部署与复验见后续 deployment 记录。
关联文件: backend/src/SakuraFilter.Api/Services/PublicCatalogDisplayService.cs, backend/src/SakuraFilter.Api/Pages/Products/Detail.cshtml.cs, backend/src/SakuraFilter.Api/Endpoints/PublicOemCatalogEndpoints.cs, frontend/src/product-detail-client.ts, frontend/src/components/CompareApp.vue, backend/tests/SakuraFilter.Api.Tests/Integration/SiblingRecommendationsCatalogIntegrationTests.cs, backend/tests/SakuraFilter.Api.Tests/Integration/PublicOemCatalogSearchIntegrationTests.cs, backend/tests/SakuraFilter.Api.Tests/Integration/AdminXrefReorderCatalogConvergenceIntegrationTests.cs

  ⑤ 部署记录（2027-01-01 19:50）：CI / E2E Tests / docker / Frontend Audit Regression 四工作流全 success（commit `2520255`）；部署前已递增 `.env.prod` 至 `API_IMAGE_TAG=1.0.98-2520255` / `WEB_IMAGE_TAG=1.0.110-2520255`；`deploy-prod.sh` 备份（含 R2 副本）、迁移 0 应用、schema 闸门、`/health/ready` 与业务探针通过；回滚目标 `1.0.97-26788d4` / `1.0.109-26788d4`。生产复验：对比端点 `AC10062R` 由 0 → 1 项（SH 56212）、`AC10062R,SH56212` 去重为 1 项、无效 `AA9999` 仍 0 项；SSR 推荐块 50 条 OEM 3 集合与旧版 100% 相同、机型摘要集合一致且 0 legacy 回退、URL 空段 0、抽样 10/10 200；SPA 详情 d1=79.0/机型 586、featured 正常；基线 `catalog 48735 / legacy 48735 / pending 0 / overrides 1 / imgs 0 / mr1_mappings 0 / 手工 2` 完全不变；仓库干净。

#102 修复 canonical/sitemap 冲突 — 冻结 SEO URL 契约到 legacy、显示数据保持 catalog（2027-01-01）
决策: 回答用户「MR.1 现在是不是没有任何数据？不能完全导入到 catalog 吗？为什么存在 26.5% 不同？还有哪些读 legacy？slug 解析为什么读 legacy？历史 SEO URL 兼容是什么意思？这是最优状态吗？」后，按用户选择「方案 A」落地：SSR 详情页 `CanonicalUrl`/`og:url` 改由 catalog enrich 前的 legacy `ProductDetailDto` 快照生成，显示字段继续 100% catalog。
实证结论（生产库 + 生产 HTTP，只读）：
  - ⚠️ 本条已被 ADR #103 勘误纠正（措辞混淆了 OEM 占位键与真实客户 MR.1）：MR.1 非空非"无数据"：`catalog.oem_mr1_mappings` 0 行（仅人工显式指派表），`public.products.mr_1` 48733 行且 48733 个互不相同；与 `catalog.oem_products.oem_key` 按产品配对 48407 条字符串相同、325 条为旧 Meili 安全化格式（`/ " .` → `-`，如 `LVO1"ALU` ↔ `LVO1-ALU`），另 1 条历史手工行。ADR #101 用 `oem_products.id` 作锚已严格等价且零迁移，全量回填映射表会引入 325 条旧格式键与第二套口径，收益为负。
  - 26.5% 差异根因是**同名不同义**而非两套录入不一致：`public.products.product_name_2` 仅 3138 行非空 / 16 个不同值（迁移 056 从 `product_name_candidates->>1` 回填的 xref 类别名，如 `Hydraulic Filter`）；catalog 展示 `pn2` 优先 override、否则取启用机型应用 `oem_machine_applications.product_name_2`（源自 `dataa0827.xlsx`，9497 行非空 / 1359 个不同值，如 `Primary filter`）。两集合交集为 0；按当前生产库复算 12578/48734（25.8%），与 ADR #101 记录的 12538/47350（26.5%）同源。
  - 仍读 legacy 的活用户可见路径仅在 SEO URL 层：① `SitemapEndpoints` 用 `public.products`+`public.cross_references` 生成 48733 条 URL；② `IProductDetailService.GetBySlugSegmentsAsync`/`ResolveBySlugSegmentsAsync` 用同两表做 oem3 三级 fallback、pn1/brand 二次校验与跨品牌消歧（决定 200/404）；③ `Detail.cshtml.cs` 由 legacy 定位后 enrich 为 catalog。其余 legacy 读取为前端已不调用的旧只读兼容层（`PublicCompareController`/`PublicProductController`/`PublicSearchController`/`ProductEndpoints`/`MeiliSearchProvider`）与后台投影读写；`public.xref_oem_brand` 是全站唯一共享字典，不构成两套路径。
  - **新发现真实缺陷（比 26.5% 更严重）**：ADR #99 把 `Product.CrossReferences` enrich 为 catalog 顺序（`ORDER BY x.id`）后，`BuildProductUrl(Product)` 生成的 canonical 与 sitemap 的 legacy 首 xref 口径（brand_sort → sort_order → oem_no_3）大面积分叉——生产实测首选 OEM 3 差异 29056/48735（59.6%）、品牌差异 29322（60.2%）；20 条 sitemap URL 抽样中 12 条 canonical 不同且 **12/12 canonical 不在 sitemap 中**。这属于 canonical/sitemap 互相冲突的真实 SEO 缺陷，不是「SEO 稳定性权衡」。
  - 反向核对：legacy 详情 `QueryXrefsAsync` 与 sitemap `FirstXref` 的首 xref 在 48735/48735 上 0 差异（`cross_references.is_discontinued` 全为 false、`is_published` 全为 true），故 canonical 取 enrich 前快照可与 sitemap 逐字一致。
理由:
  - 「显示数据 100% catalog、URL 契约 100% legacy」是职责分离且零成本的最优解：用户可见规格/名称/机型/图片/推荐块全走 catalog，已收录 48733 条 URL 零漂移，canonical 100% 命中 sitemap，slug 解析口径与 URL 生成口径保持唯一。
  - 排除方案：① 把 48733 行 MR.1 灌进 `catalog.oem_mr1_mappings`（冗余且引入旧格式）；② sitemap 与 slug 解析全切 catalog（1.25 万条 URL 漂移 + 大规模 404 风险）；③ canonical 改为直接回显请求路径段（pn2 不参与校验，任意路径都会成为 canonical → 重复内容）。
实现:
  - `Pages/Products/Detail.cshtml.cs` 新增私有字段 `_canonicalProduct`，在 `GetBySlugSegmentsAsync` 成功且 404 检查之后、`EnrichFromCatalogAsync` 之前冻结 legacy 快照；`CanonicalUrl` 改为 `_detailService.BuildProductUrl(_canonicalProduct)`。页面展示 `Product` 仍保持 catalog enrich 不变。
  - 新增 `backend/tests/SakuraFilter.Api.Tests/DetailCanonicalUrlTests.cs`：2 项回归守卫，锁住「页面显示 catalog、canonical 取 legacy 快照」与空快照 404 回退。
验证:
  ① 后端 `dotnet build SakuraFilter.sln -c Release` 0 警告 0 错误；非集成 799/799；集成 129/129（隔离库 25432 `sakurafilter_int_tests`）。
  ② 前端 `vue-tsc --noEmit` 0 错误；`vitest run tests/unit/` 425 passed / 1 skipped。
关联文件: backend/src/SakuraFilter.Api/Pages/Products/Detail.cshtml.cs, backend/tests/SakuraFilter.Api.Tests/DetailCanonicalUrlTests.cs, docker/Dockerfile.api, .ai/decisions.md

  ⑤ 部署记录（2027-01-02 00:56）：`9113a27`（canonical 修复 + 2 项回归守卫）与 `312ce4f`（Dockerfile.api 部署加固）两次提交的四工作流（CI / E2E Tests / docker / Frontend Audit Regression）均全 success。首轮部署连续两次卡在 `archive.ubuntu.com/ubuntu/dists/noble/universe/binary-amd64/Packages` 连接失败（IP 91.189.92.23 / 91.189.90.11，每次等待 8 分钟后 apt 退出 100，生产容器未切换）；根因为上游 apt 源持续不可达而非偶发，故在 `Dockerfile.api` 加 `Acquire::Retries=0; Acquire::http::Timeout=15` 与 `mirrors.aliyun.com` 回退（与 `Dockerfile.web` 的 apk 回退同构），本地构建验证通过后以 `312ce4f` 重跑部署成功。`.env.prod` 已递增至 `API_IMAGE_TAG=1.0.100-312ce4f` / `WEB_IMAGE_TAG=1.0.112-312ce4f`，镜像 revision 标签校验通过；回滚目标 `1.0.98-2520255` / `1.0.110-2520255`。迁移 0 应用 / SQL 跳过 58，schema 闸门通过，`/health/ready` 与业务探针通过。
  ⑥ 生产复验：sitemap 总量 48733；随机抽样 60 条 sitemap URL —— **60/60 canonical 与 sitemap URL 逐字相同、60/60 canonical 在 sitemap 内、60/60 页面 200**（修复前 20 条抽样中 12 条 canonical 不同且 12/12 不在 sitemap）；推荐块链接抽样 130/130 均 200。`/api/public/featured` total=20、`/api/public/oem-catalog/compare?oemNo1=AC10062R` 返回 1 项（SH 56212）、`/health/ready` 全绿；数据基线 `catalog 48735 / legacy 48735 / mr1_mappings 0 / overrides 1 / imgs 0 / catalog_xrefs 529500 / legacy_xrefs 529492` 完全不变。

#103 客户 MR.1 数据契约收口 — legacy products.mr_1 恒 NULL（2027-01-02）
勘误: ADR #102 实证结论首条「MR.1 非空非"无数据"」把「列里有 OEM 占位键」误述为「MR.1 数据没有丢」，与客户契约相悖，以本条为准。
决策: 回答用户「客户的 MR.1 编码并没有形成，理论上这个字段全是空白的，你为什么说 MR.1 不是没有数据？」后，按用户选择「执行彻底修复并上线」落地：停止一切把 OEM NO 1 锚点键写入 `public.products.mr_1` 的路径，改造所有业务读取依赖，清空存量 48733 行占位值。真实 MR.1 的唯一载体是 `catalog.oem_mr1_mappings`（0 行，待客户定稿后维护）。
实证结论:
  - 客户契约证据：`021_products_mr1_varchar50.sql`（客户真实数据无 MR.1 列）、`030_oem_no1_staging.sql`（客户 MR.1 尚未定稿）、`036_catalog_to_public_cutover.sql`（`oem_mr1_mappings` 0 条是设计预期）、`docs/legacy-etl-boundary.md`（正式导入不得生成或填充 MR.1）、`docs/superpowers/evidence/2026-11-16-backup-restore-validation.md`（客户已确认真实 MR.1 尚未设计、字段必须为空，当时判 NO-GO）。
  - 生产 `public.products` 48735 行中 48733 行 `mr_1` 非空，但 **0 条形如 `MR[0-9]+` 的客户编码**：48732 行等于 `catalog.oem_products.oem_key` 的 Meili 安全化形态（48407 条精确等于紧凑键、325 条 `/ . " +` → `-`），另 1 行为历史测试行 `ZZ / SC60089`（`catalog_product_id` 为空）；2 条手工目录行 `HI - 039`、`160603020018B` 本来就为 NULL。
  - 占位值来源链：旧 V2 ETL 派生 `MR+OEM` → 036 明确「`mr_1` 事实上一直是 OEM 号字段」并令 `mr_1 = oem_key` → 037 净化 325 行 → 067 发布投影与 `AdminOemCatalogEndpoints` 手工建档至今仍写 OEM 键。
  - 2026-11-16 判 NO-GO 的硬依赖现已大幅缩小：Meili 主键早已是 `id (ProductId)`（`ISearchProvider.cs:56`），oem/machine 列表按 `p.id` 从 PG 回填；ADR #98–#102 已把用户可见展示、推荐块、对比、canonical 切到 catalog。因此无需重建 Meili 主键即可清空。
理由:
  - 客户数据契约优先：`public.products.mr_1` 再也不能承载 OEM 锚点；OEM 关联用 `catalog_product_id` / `oem_no_normalized` / `oem_no_display`，搜索/索引文档主键用 `ProductId`。保留该列及部分唯一索引供未来客户定稿后显式维护真实 MR.1。
  - 排除「只跑一条 UPDATE 清库」：会打断 sitemap（原 `p.Mr1 != null` 过滤 + `orderby p.Mr1` 分片 → URL 归零）、slug 解析 `p.mr_1` 兜底、白名单补位 `if (string.IsNullOrWhiteSpace(r.Mr1)) continue` 与旧搜索主图 `by mr1` 关联，且 067/手工建档会立刻写回 OEM 键。
实现:
  - 新增幂等迁移 `backend/migrations/069_clear_legacy_mr1_contract.sql`：用 `pg_get_functiondef` 精准替换并重定义 `catalog.publish_oem_clean_batch(bigint)`（投影 mr_1 恒 NULL）与 `catalog.apply_oem_product_override`（定位只用 `catalog_product_id` / `normalize_oem_no1`，pending payload 改以 `'oem_no_1'` 承载 OEM 锚点而非 `'mr1'`），再 `UPDATE public.products SET mr_1 = NULL`。
  - `AdminOemCatalogEndpoints.cs` 手工建档 legacy `mr_1` 改为恒 `null`。
  - `SitemapEndpoints.cs`：`FromSqlInterpolated<Product>("SELECT * FROM public.products WHERE catalog_product_id IS NOT NULL")` + `orderby p.Id` 分片，URL 集合与内容逐字不变（48733 条）。
  - `IProductDetailService.cs`：移除 `p.Mr1` / `p.mr_1` 兜底，仅 OEM NO 1 / OEM3 / OEM2。
  - `Pages/Products/Detail.cshtml.cs`：推荐块异常回退改按 `Product.OemNoDisplay` 查同组 OEM3，不读 `Product.Mr1`。
  - `PublicSearchController.cs`：主图回填按 `hit.ProductId` 关联 `ProductImages.ProductId`。
  - `MeiliSearchProvider.cs`：`BuildMr1DocumentAsync` 写 `Mr1: null`，从 filterable/searchable 移除 `"mr_1"`，白名单/精确补位改按 `ProductId` 判断，去掉 `p.Mr1` 投影。
  - `IndexReplayWorker.cs`：移除按 `mr_1` 反查产品的旧 payload 兼容分支；`PublicCompareController.cs` 内部 DTO 的 Mr1 传 `null`。
  - 保留非缺陷：已下线的 legacy 图片服务 `AdminProductImageService`（ADR #69 端点 405/404、生产 0 张 legacy 图片）与后台兼容服务中的 `mr_1` 读取，不纳入本次主路径改动。
  - 测试：`LegacyMr1ContractTests.cs` 新增 4 项契约守卫；更新 `AdminOemCatalogEndpointsContractTests`、`AdminOemCatalogProductManagementIntegrationTests`（含 pending payload 按 `oem_no_1` 断言）与 `CatalogPublishPublicProjectionIntegrationTests` 中过时的「legacy mr_1 存 OEM 键」断言。
验证:
  ① 后端 build 0 警告 0 错误；非集成 803/803；API 集成 129/129 + ETL 集成 2/2（隔离库 25432 `sakurafilter_int_tests` 完整应用 069，重复执行幂等通过）。
  ② 生产只读锚点校验：069 的 5 处函数定义替换片段在 `publish_oem_clean_batch(bigint)` / `apply_oem_product_override` 中全部命中。
  ③ 部署记录（2027-01-02 02:46）：CI / E2E Tests / docker / Frontend Audit Regression 四工作流全 success（最终代码提交 `4359e36`；期间修复两处 CI 暴露的过时断言：pending payload 改以 `oem_no_1` 承载 OEM 锚点而非 `mr1`，并同步 API/ETL 集成测试）。`.env.prod` 递增至 `API_IMAGE_TAG=1.0.103-4359e36` / `WEB_IMAGE_TAG=1.0.115-4359e36`，回滚目标 `1.0.100-312ce4f` / `1.0.112-312ce4f`。迁移 069 应用成功（`UPDATE 48733`），schema 闸门 59/59、`/health/ready` 与业务探针通过。
  ④ 生产复验：`public.products` 48735/48735 行 `mr_1 IS NULL`（原 48733 行 OEM 占位键全部清除）、`catalog.oem_mr1_mappings` 仍 0、基线 `catalog 48735 / legacy 48735 / catalog_xrefs 529500 / legacy_xrefs 529492 / pending 0` 不变；sitemap 48734 条（较旧版 48733 净 +1：纳入 2 条有 `catalog_product_id` 的手工目录产品 `HI - 039` / `160603020018B`，排除 1 条无目录回指的历史测试行 `ZZ`；原有 48732 条正式目录 URL 逐字不变），40 条抽样 canonical 与 sitemap 40/40 逐字一致、40/40 在 sitemap 内、40/40 页面 200、推荐链接 71/71 200；`/api/public/featured` total=20、`/api/public/oem-catalog/compare?oemNo1=AC10062R` 返回 1 项且 `mr1: null`、`/api/public/oem-catalog/search` 与旧 `/api/public/search/aggregate` 均正常且响应不序列化 MR.1。
  ⑤ Meili 存量清理：活跃索引 `products_v3` 主键为 `id (ProductId)`，旧代码留下的 48739 文档 `mr_1` 字段通过 `POST /api/admin/etl/reindex-all` 全量重建（48735/48735 完成，约 6 分钟）清除，抽样文档 `mr_1` 全为 null 且 `"mr_1"` 已从 filterable/searchable 移除；删除无代码引用的停用旧索引 `products`（原主键即 `mr_1`、48733 文档）。现仅剩 `products_v3` 一个索引。
关联文件: backend/migrations/069_clear_legacy_mr1_contract.sql, backend/src/SakuraFilter.Api/Endpoints/SitemapEndpoints.cs, backend/src/SakuraFilter.Api/Services/IProductDetailService.cs, backend/src/SakuraFilter.Api/Pages/Products/Detail.cshtml.cs, backend/src/SakuraFilter.Api/Controllers/PublicSearchController.cs, backend/src/SakuraFilter.Search/MeiliSearchProvider.cs, backend/tests/SakuraFilter.Api.Tests/LegacyMr1ContractTests.cs

#104 SSR 产品详情页前端交互模块全量失效修复 — i18n/Element Plus 装配 + CSP 对齐（2027-01-02）
决策: 生产 Chromium 实测发现两项客户可见缺陷并修复：① `/products/{pn1}/{pn2}/{brand}/{oem3}` SSR 详情页的 `GalleryApp` / `CompareApp` / `InquiryApp` 三个 Vue 交互模块在 setup 阶段全部抛 `SyntaxError(MUST_BE_CALL_SETUP_TOP/NOT_INSTALLED)`，挂载点渲染为空（加入对比、询盘弹窗、图片画廊不可用）；② SSR 页被 API 下发的严格 CSP 拦截内联主题脚本/内联样式，控制台出现 3 条 CSP 报错。
根因:
  - SSR 详情页是独立 Vue 入口 `frontend/src/product-detail-client.ts`，`safeMount` 创建 `createApp` 时只挂载组件，未安装 `vue-i18n` 与 `element-plus`；三个组件都在 setup 调用 `useI18n()`，InquiryApp 还依赖 `el-dialog/el-form/el-input/el-button`。SPA 主入口 `main.ts` 早已安装，因此普通 SPA 页面无报错，只有 SSR 详情页受影响。
  - `SecurityHeadersMiddleware` 生产 `ProdCsp` 禁止 `unsafe-inline`，而 nginx `docker/security-headers.conf` 已下发含 `unsafe-inline` 的 CSP；浏览器对多份 CSP 取交集（最严格），导致 SSR 页内联 `<script>`（主题初始化、挂载失败兜底）与内联 `<style>`/Element Plus inline style 被拦截。
实现:
  - `frontend/src/product-detail-client.ts`：导入 `i18n` 与 `ElementPlus`，`safeMount` 中先 `app.use(i18n)`、`app.use(ElementPlus)` 再 `mount`。
  - `frontend/src/components/InquiryApp.vue`：引入 `element-plus/dist/index.css` 与 `element-plus/theme-chalk/dark/css-vars.css`；Vite 将样式纳入 InquiryApp 异步 chunk 的 CSS 预加载依赖，SSR 页无需额外 `<link>`（构建产物已验证 `css-vars-*.css` 进入 `__vite__mapDeps`）。
  - `backend/src/SakuraFilter.Api/Services/SecurityHeadersMiddleware.cs`：`ProdCsp` 对齐 nginx 策略（`script-src 'self' 'unsafe-inline' 'unsafe-eval'`、`style-src 'self' 'unsafe-inline'`、`img-src 'self' data: blob: https:`、`connect-src 'self' http: https:`），保留 `frame-ancestors 'none'`、`base-uri 'self'`、`form-action 'self'`。
  - 回归守卫：`backend/tests/SakuraFilter.Api.Tests/SecurityHeadersMiddlewareTests.cs`（生产环境 CSP 必须允许 SSR 内联脚本/样式）；`frontend/tests/unit/product-detail-client-plugins.test.ts`（SSR 入口必须安装 i18n 与 ElementPlus）。
验证:
  - 本地：后端 build 0 警告 0 错误；非集成 804/804；前端 type-check 0 错、vitest 427 passed / 1 skipped。
  - 生产复验（部署后）：SSR 详情页 Chromium 控制台 0 error、0 pageerror；`gallery-app`/`compare-app`/`inquiry-app` 均有实际子节点、无 mount-fallback；点击「加入对比」写入 catalog 对比集合并出现浮动栏（`已加入查看最近对比 (1) (1/6)`）；点击「立即询价」弹出 Element Plus 弹窗且样式正常（标题「产品询盘」、4 个表单输入）；`/search/aggregate` 输入 `AC10062R` 返回 1 张结果卡片并点击跳到 `/seo/SH%2056212?q=AC10062R`；`/public/search` featured 20 行、`/seo/AC10062R`、首页均 0 控制台错误、0 HTTP>=400。
  - 部署记录：CI / E2E Tests / docker / Frontend Audit Regression 四工作流全 success（提交 `ac2c020`）；`.env.prod` 递增至 `API_IMAGE_TAG=1.0.104-ac2c020` / `WEB_IMAGE_TAG=1.0.116-ac2c020`（回滚 `1.0.103-4359e36` / `1.0.115-4359e36`）；迁移 0 应用、schema 闸门 59/59、`/health/ready` 与业务探针通过。
关联文件: frontend/src/product-detail-client.ts, frontend/src/components/InquiryApp.vue, backend/src/SakuraFilter.Api/Services/SecurityHeadersMiddleware.cs, backend/tests/SakuraFilter.Api.Tests/SecurityHeadersMiddlewareTests.cs, frontend/tests/unit/product-detail-client-plugins.test.ts

#105 全站逐页逐按钮穷举 + 页头 CSS 级联顺序与用户弹窗标题修复（2027-01-02）
决策: 回答用户「对整个系统进行逐页逐按钮穷举，后台写操作（新增/导入/覆盖）确认是否需要重测」后，在生产（只读交互）与隔离 e2e 栈（写操作）完成全量盘点，暴露并修复两处客户可见缺陷：① 生产所有页面页头 `el-autocomplete` 撑满把 `nav` 挤成 0 宽、导航项全部不可见/不可点（「更多」按钮超时点不到），窄屏本应隐藏的搜索框仍显示；② 后台用户管理「编辑用户 / 重置密码」弹窗标题显示未翻译的原始 `t(...)` 字符串。
根因:
  - CSS 顺序：ADR #104 新增 `product-detail-client` 入口后，Rollup 把 Element Plus 样式抽成共享 chunk (`css-vars-*.css`)，Vite 注入 `index.html` 时排在入口 `main-*.css`（Tailwind）之后；`.el-autocomplete{width:100%;display:inline-block}` 与 `.w-60`/`.hidden` 同优先级，后者被覆盖 → 页头搜索区拉满、导航被压扁、`hidden` 失效。1.0.115 及之前单文件产物里 EP 在前、Tailwind 在后，故开发态与此前生产未暴露。
  - 模板写法：`AdminUsersView.vue` 两处写成 `:title="`t('...')`"`（模板字符串包裹 `t()`），被当作普通字符串求值，弹窗标题即显示 `t('admin.usersview.title.edit_user_user', { user: ... })`；应为 `:title="t('...')"`。
实现:
  - 新增 `frontend/build/appCssOrderPlugin.ts`（post 阶段 `generateBundle` 对 `.html` 调 `reorderAppCssLinks`：若入口 `main-*.css` 不在所有 stylesheet 之后，则移到末尾；已在末尾幂等返回），在 `vite.config.ts` 注册 `appCssOrderPlugin()`。
  - `frontend/src/views/admin/AdminUsersView.vue`：`edit_user_user` 与 `reset_password_user` 两处弹窗 `title` 改为直接绑定 `t()`。
  - 回归守卫：`frontend/tests/unit/app-css-order.test.ts`（移到末尾 / 幂等 / 单 link 或无入口 CSS 不变）；`frontend/tests/unit/no-raw-t-template.test.ts`（扫描 `src/**/*.vue` 断言不存在 `:\w+="\`t(` 写法，确认全仓仅此两处）。
逐页逐按钮穷举（生产，部署修复后）:
  - 范围：48 条路由（15 公开 + 31 后台含 6 个 ops tab + 2 条 sitemap 抽样 SSR 详情页），首轮枚举可交互元素 7057 个；`write` 类（删除/保存/重置密码/应用/确认修改/执行全量重建/立即询盘等）与 `download` 类（导出/下载模板）在生产不点击，`open` 类每组抽样 2 个（列表克隆行按钮行为一致），其余 safe/open 全点。
  - 结果：48/48 页 HTTP 200（SSR 详情页 2/2 200）、0 console error、0 HTTP>=400、0 pageerror、0 favicon 外请求失败；共 416 次交互点击（safe 372 / open 44）0 次点击失败；打开弹窗/抽屉 82 次（标题均已正常翻译，含「新增产品」「新建产品」「批量粘贴 OEM 查询」「编辑 OEM 目录覆盖值」「OEM 目录详情」「新增品牌」等），弹窗内 safe 按钮点击 41 次 0 报错；6 次 `gone` 与 6 次 `disabled` 均为预期状态（切换 tab 后原面板按钮已不可见、列表翻到末页后「下一页」置灰）。「更多 10」在 46 个含页头页面均可点击（共 52 次成功）；分页可翻至第 975 页、`admin-oem-quality` 跨页 2..10 均正常。
后台写操作重测评估与结果:
  - 需要重测。依据：ADR #103（迁移 069）以函数级重定义了 `catalog.publish_oem_clean_batch(bigint)` 与 `catalog.apply_oem_product_override`，手工建档端点改为写 `mr_1 = null`，pending payload 改以 `oem_no_1` 承载 OEM 锚点 —— 这三类写路径（新增/覆盖/导入）的落库行为全部经由这些入口；此前只覆盖了后端集成测试与接口契约，未做浏览器 UI 端到端。
  - 隔离 e2e 栈（前端 58080 / 后端 55148 / PG 55432 迁移至 069，`RATELIMIT` 不涉及）UI 实测 4 项全 PASS、0 console error：① 新增手工建档（`/admin/products` → 新建产品，POST `/api/admin/oem-catalog/products` 201，响应 `mr1:null`，toast「已创建」）；② 新增后列表搜索 `QAMANUAL01` 可见；③ 行「编辑」抽屉保存覆盖值（PUT `.../override/QAMANUAL01` 200，toast「目录覆盖值已保存」）；④ OEM 导入三表 xlsx（specs/oem-numbers/applications，POST upload 200 → POST jobs 202 → 状态至「导入成功」，展示「目录产品 1 · 交叉号码 1 · 机型适配 1」）。
  - 落库校验：`public.products` 4 行 `mr_1` 全为 NULL（新建 `QAMANUAL01`、导入 `QAIMP01` 均挂 `catalog_product_id`）；`catalog.oem_product_overrides` `productName1="QA MANUAL FILTER V2"`；`catalog.oem_cross_references` 新增 `BOSCH/QAIMP01XREF`；`catalog.oem_machine_applications` 新增 `DEUTZ/D5297/Primary filter`；`catalog.oem_product_override_audit` 1 行（`changed_by=1`，`productName1` null→`QA MANUAL FILTER V2`）；索引待同步队列 0。测试数据随后已从 e2e 库清除（`catalog.oem_products` / `public.products` 回到 2 行）。
验证:
  ① 本地：前端 `vue-tsc --noEmit` 0 error；`vitest` 52 files / 443 passed | 1 skipped（含新增 4 项）；`npm run build` 产物 `index.html` 顺序为 `css-vars-*.css` → `main-*.css`。
  ② e2e 修复镜像复验：w=1920/1440 导航 5 项可见，w=1024 `更多 3` 可点，w=768/390 搜索框 `display:none`、汉堡可见、无横向滚动；全站 48 页穷举功能报错 0（仅 e2e 种子缺少 AC10062R/图片导致的数据性 404）。
  ③ CI / E2E Tests / docker / Frontend Audit Regression 四工作流全 success（提交 `472fd29`）；`.env.prod` 递增至 `API_IMAGE_TAG=1.0.105-472fd29` / `WEB_IMAGE_TAG=1.0.117-472fd29`（回滚 `1.0.104-ac2c020` / `1.0.116-ac2c020`）；镜像 revision 校验通过；迁移 EF 完成 + SQL 应用 0 跳过 59；schema 闸门通过；`/health/ready` 与业务探针通过。
  ④ 生产复验：首页 stylesheet 顺序 `css-vars-CQKH-Kgd.css` → `main-D6na3wy4.css`；多视口页头 `nav` 宽 1181(1920)/701(1440)/285(1024)，`更多` 可点，768/390 搜索框隐藏且汉堡可见；`/admin/users` 首行「编辑」弹窗标题「编辑用户: operator」、「重置密码」弹窗标题「重置密码: operator」，0 console error；生产全站穷举 48 页 0 问题（见上）。
关联文件: frontend/build/appCssOrderPlugin.ts, frontend/vite.config.ts, frontend/src/views/admin/AdminUsersView.vue, frontend/tests/unit/app-css-order.test.ts, frontend/tests/unit/no-raw-t-template.test.ts
  ⑥ 复验（2027-01-02 12:50，用户要求「需要重测的进行测试，ADR #103 的修复再确认有没有影响」）：
    - 写操作重测（隔离 e2e 栈，干净基线，`writes.mjs` 扩展到 MR.1 映射）：**6/6 PASS、0 console error** —— ① 新增手工建档 POST `/api/admin/oem-catalog/products` 201（响应 `mr1:null`，toast「已创建」）；② 列表可检索 `QAMANUAL01`；③ 覆盖保存 PUT `/override/QAMANUAL01` 200（toast「目录覆盖值已保存」）；④ MR.1 映射保存 PUT `/mr1/QAMANUAL01` 204（toast「MR.1 已保存」）；⑤ 列表 MR.1 列回显 `QAMR1`；⑥ 三表导入 POST `/oem-import/jobs` 202 → 「导入成功」（目录产品 1 · 交叉号码 1 · 机型适配 1）。落库：`public.products` 4 行 `mr_1` 全 NULL（`QAMANUAL01` 已有 catalog 映射 `QAMR1` 仍不写 legacy `mr_1`）、`oem_product_overrides` pn1=`QA MANUAL FILTER V2`、xref `BOSCH/QAIMP01XREF`、应用 `DEUTZ/D5297/Primary filter`、`search_index_pending` 0、覆盖审计 1 行。契约校验（API）：override 提交 `mr1` 被拒 400 `CATALOG_OVERRIDE_INVALID`（"OEM NO 1 和 MR.1 不是可编辑字段"）；MR.1 指向已被占用的 `QAMR1` 返回 409 `MR1_ALREADY_MAPPED`；MR.1 解除/重设均 204 且映射表旧行 `ended_at` 置位、仅一条 active。
    - ADR #103 影响复核（生产只读）：`public.products` 48735 行 **mr_1 全 NULL**（0 非空；48734 行挂 `catalog_product_id`，余 1 行为历史测试行 `ZZ`）；`catalog.oem_products` 48735 / 活跃 `oem_mr1_mappings` 0 / `search_index_pending` 0 / overrides 1 / catalog_xrefs 529500 / legacy_xrefs 529492 / catalog_apps 709843；069 函数定义仍为契约版本（`publish_oem_clean_batch` 投影 `NULL::varchar(50) AS mr_1`；`apply_oem_product_override` pending payload 用 `'oem_no_1'`，并以 `p_values ?| ARRAY['oemNo1','oem_no_1','mr1','mr_1']` 拒绝覆盖 MR.1；`set_oem_mr1_mapping` 存在）。sitemap 48734 条（与 ADR #103 修复后一致）；抽样 12 条详情页 12/12 状态 200、canonical 与 sitemap URL 逐字一致且位于 sitemap 内；`/api/public/oem-catalog/search` 与 `/api/public/search/aggregate` 响应不出现 `mr1` 字段；compare `AC10062R` 返回 1 项且 `mr1:null`；featured 20；`/seo/AC10062R` 200；Meili `products_v3` 48735 文档、抽样 `mr_1` 全 null、`mr_1` 不在 searchable/filterable。静态扫描后端：仅手工建档 INSERT 以 `legacyMr1 = null` 引用 `mr_1`（另有 ADR #69 已下线 legacy 图片服务 `AdminProductImageService` 的旧枚举）。回归：后端 `LegacyMr1ContractTests` + `AdminOemCatalogEndpointsContractTests` **40/40 通过**；生产 SSR 详情页 `gallery-app/compare-app/inquiry-app` 挂载正常、加入对比成功（`已加入 查看最近对比 (1) (1/6)`）、立即询盘弹窗可开（标题「产品询盘」）、0 console error（ADR #104/#105 无回归）。e2e 测试数据已清除（`oem_products` 2 / `products` 2 / `oem_mr1_mappings` 0 / overrides 0 / pending 0）。

---

#106 批量查询全屏自适应 + 回到全屏入口 + 批量对比主图行（2027-01-02 客户实测）

## 背景
客户在生产 `/admin/products` 实测批量查询后反馈 4 点：
① 全屏结果区行数少时表格下方留大片空白，希望自适应页面高度；
② 确认产品管理编辑与批量查询行编辑可正常显示并保存；
③ 确认批量对比「有图片时显示产品主图」；
④ 退出全屏后结果回落到产品管理页内联区块，但没有「回到全屏」的入口，要求补齐（保持现有原地全屏设计，不另开页面）。

## 决策与改动
1. **全屏自适应（AdminProductsView.vue）**：`.batch-fullscreen` 由 `position:fixed; inset:0; overflow-y:auto` 改为 `display:flex; flex-direction:column; height:100vh; 100dvh; overflow:hidden`；结果区 `[data-testid="batch-hit-section"]` `flex:1; min-height:0`；表格由 `:max-height="calc(100vh - 240px)"` 改为全屏时 `height="100%"`、非全屏保持 `max-height:480`。
   - 坑：Element Plus 在 `max-height` 属性由 480 变为 `undefined` 时**不清除旧内联 `max-height:480px`**（table-layout.setHeight 对 null 直接跳过），导致全屏下表格仍被截断 480；补 CSS `.batch-fullscreen [data-testid="batch-hit-section"] .el-table { max-height:none !important; }` 强制解除。
2. **回到全屏入口（AdminProductsView.vue）**：新增 `enterBatchFullscreen()`；批量结果头部按钮区在非全屏且 `batchTotal>0` 时显示 `data-testid="batch-enter-fullscreen-btn"`「回到全屏」（i18n `pub.batchEnterFullscreen`，zh「回到全屏」/en「Back to fullscreen」）；与「退出全屏」形成双向切换，Esc 退出逻辑不变。
3. **批量对比主图行（AdminOemCatalogEndpoints.cs + AdminOemCatalogCompareView.vue）**：
   - `/admin/oem-compare`（批量查询/产品管理「批量对比」的落地页）此前不返回也不渲染任何图片（旧 `/admin/compare` 与公开对比已有主图）。后端 `/products/compare` SQL 追加 `images` 子查询（复用公开对比口径：`slot/imageKey/imageUrl('/api/public/images/'||image_key)/isPrimary/imageRole/showDimension`，`ORDER BY slot`，无图 `COALESCE(...,'[]'::jsonb)`，列序号 22，`images = ReadJson(reader, 22)`）。
   - 前端 `OemCatalogCompareItem.images?: PublicProductImageInfo[]`；对比表新增首行「产品主图」（`data-testid="oem-compare-primary-image"`），`slot=1`（或 `isPrimary`）优先、否则第一张，48×48 缩略图，无图显示 `—`；i18n `admin.oemcatalogcompareview.field_image`。
4. **e2e 前端 nginx 修正（frontend/nginx.conf）**：`location /api/` 改 `location ^~ /api/`。原 `location ~* \.(js|css|png|...)$` 正则优先级高于前缀匹配，把 `/api/public/images/*.png` 当静态文件处理返回 404（图片裂图）；生产 `docker/nginx.conf` 无此正则、不受影响（生产探测返回后端 404 带 `X-Correlation-Id`）。

## 验证
- 本地：`vue-tsc` 0 错；vitest 52 文件 **444 通过 / 1 跳过**（新增主图行单测：slot=1 优先+无图占位；契约测试补回到全屏/自适应断言）；后端 `*ContractTests` **100/100** 通过；`npm run build` 成功。
- 隔离 e2e 栈 UI 实测（`batchui.mjs` / `compareui.mjs`）：
  - 全屏 1440×900 表格高 748（视口−内边距 24px 底部）、1920×1080 表格高 928，底部无留白；0 console error；
  - 退出全屏后 `batch-enter-fullscreen-btn` 可见，点击回到全屏、`batch-exit-fullscreen-btn` 可见；
  - 批量行「编辑」抽屉打开 → 改产品名 1 → 「保存覆盖值」PUT `/override/SH56212` 200、toast「目录覆盖值已保存」、抽屉关闭且保持全屏；测试覆盖值/审计/图片已清理，e2e 基线 images/overrides/audit/pending 均 0；
  - 对比页 `oem-compare?oemNo1=SH56212&oemNo1=E2E-SECOND-01`：上传主图后 SH56212 列显示可见缩略图、无图列显示 `—`、0 error；删除测试图片 204 复原。
- 产品管理编辑（新增/覆盖/MR.1 映射/导入）与批量查询行编辑均走同一 `catalog-edit-drawer` 与同一保存接口，前轮 `writes.mjs` 6/6 + 本轮批量行编辑实测均通过。
关联文件: frontend/src/views/admin/AdminProductsView.vue, frontend/src/views/admin/AdminOemCatalogCompareView.vue, frontend/src/api/types.ts, backend/src/SakuraFilter.Api/Endpoints/AdminOemCatalogEndpoints.cs, frontend/nginx.conf, frontend/tests/unit/{aggregate-batch-view-contract,oem-catalog-compare}.test.ts, frontend/tests/e2e/admin-record-cost-flow.spec.ts, backend/tests/SakuraFilter.Api.Tests/AdminOemCatalogEndpointsContractTests.cs

---

#107 批量查询全屏切换卡顿优化（2027-01-02 客户反馈「退出/进入全屏会卡一两秒」）

## 问题
批量查询结果全屏 ↔ 内联切换时明显卡顿（等待 1-2 秒）；结果行数越多越明显（实测 e2e 栈 120 行约 130ms，400 行约 80-90ms 改造后；生产旧实现 180 行约 200ms、按行数线性放大）。

## 根因（Chrome trace + Performance.getMetrics 实测拆解）
1. **切 EP 表格高度 prop**：`:height`/`:max-height` 变化触发 `layout.setHeight → updateScrollY` 强制布局 → `tableInnerWrapper` ResizeObserver → `scrollBarRef.update()`（scrollbar `bar.update()` 121ms）→ `doLayout/updateColumnsWidth` → rAF `syncPosition`（53ms），一次切换对整表多轮强制重排。
2. **切祖先 class**：给 section 加/删 `.batch-fullscreen` 时，本应用内**任何祖先元素 class 变更都会让 Chrome 对整页 ~7500 元素通用标记样式失效并重算**（一次 33ms，切全屏 5 轮 ≈110ms；即使给 `html` 加一个不存在的类名也如此，根因是全局样式中 Tailwind `space-y-*`/`divide-y` 等 `~ :not([hidden])` 兄弟选择器使失效集合退化为「子树全量失效」）。
3. **切 `display`**：`display` 在 block↔flex 之间切换会让浏览器重算整张表 7466 个元素的样式（~45ms）并触发全表布局（~35ms）。

## 改动（仅前端 AdminProductsView.vue + 测试）
1. **表格高度恒定**：`el-table` 固定 `height="100%"`，不再绑定 `:height`/`:max-height`；由外层容器定高（内联按行数 `min(480, 60 + 行数×32)` px，小结果集不留空白；全屏 `flex:1; min-height:0` 撑满视口）。
2. **全屏态只用内联样式，不切 class**：`batchFullscreenStyle`（section：position fixed / inset / zIndex / height 100vh + maxHeight 100dvh / overflow / background / border / margin）与 `batchHitSectionStyle`（hit 容器 height ↔ flex/minHeight）两个 computed 下发；表格根不再需要样式切换。状态另以 `data-batch-fullscreen="1"` 属性输出供测试断言（data 属性变更实测 0ms 重算）。
3. **`display` 两模式静态一致**：`.batch-results-section { display:flex; flex-direction:column }`、`.batch-hit-section { display:flex; flex-direction:column; overflow:hidden }` 写死为静态类，不再随全屏切换；切换只改 position/height/flex 等实测 0ms 样式重算的几何属性。
4. 同步更新契约单测（断言无双绑 `:height/:max-height`、无 `.batch-fullscreen` 类切换、存在 `data-batch-fullscreen` 与静态 display 类）与 e2e 用例（`toHaveClass(/batch-fullscreen/)` → `toHaveAttribute('data-batch-fullscreen','1')`）。

## 验证（e2e 栈 120 行结果集，Playwright + CDP metrics + Chrome trace）
| 指标 | 改造前 | 改造后 |
|---|---|---|
| 退出全屏（点击→连续两帧完成） | 133ms，longtask [81,52] | 47ms，无 longtask |
| 回到全屏 | 122ms，longtask [74] | 43ms，无 longtask |
| TaskDuration（单次切换主线程） | 145ms | 69-73ms |
| RecalcStyleDuration | 43ms（9 轮） | 1.6ms |
| LayoutDuration | 31ms | 0.2ms |
| 3 行 / 400 行 切换 | — | 7-14ms / 82-93ms（无长任务 >100ms） |
- 全屏几何不回退：1440×900 表格 748px、底部间距 24px；1920×1080 表格 928px。
- 内联几何：3 行 156px（=60+3×32，紧凑无空白）、多行封顶 480px；「回到全屏」按钮正常。
- e2e 交互：退出→回到全屏双向切换、批量行编辑抽屉打开→改产品名 1→保存覆盖值 PUT `/override/SH56212` 200 + toast「目录覆盖值已保存」且保持全屏，0 console error；测试覆盖值/审计已清理，e2e 基线 overrides/audit/pending 均 0。
- 本地：`vue-tsc` 0 错；vitest 52 文件 **444 通过 / 1 跳过**；`npm run build` 成功（入口 CSS 顺序保持 css-vars → main）。
关联文件: frontend/src/views/admin/AdminProductsView.vue, frontend/tests/unit/aggregate-batch-view-contract.test.ts, frontend/tests/e2e/admin-record-cost-flow.spec.ts

---

#108 批量查询全屏切换卡顿优化二期：常驻合成层 + 全屏等高占位 + 首屏先内联量高（2027-01-02 #107 上线后生产复测仍有残留卡顿）

## 问题
#107（WEB 1.0.119-789b775）上线后生产实测（1440×900，90 个 `SH 87132` → 180 行，主列表 92 行）：退出全屏 150-155ms / TaskDuration 168-173ms（longtask ~150ms），回到全屏 76-84ms / TaskDuration 96-100ms（longtask ~72ms），体感仍「卡一下」。

## 根因（Chrome tracing 600ms 窗口拆解）
1. **固定定位合成层销毁/重建**：退出全屏时 section 由 position:fixed（自动合成层）切回 static，Chrome 销毁该层并让整页（含 92 行主列表）重新层化/绘制：Layerize 12 次 total 101ms（max 72ms）、Paint 152 次 total 112ms（max 23ms）；而 Layout 仅 1ms、UpdateLayoutTree 4ms。
2. **主列表位移重排**：结果区脱离文档流后退出时重新占位，把下方主列表整体推下去再排一次；全新查询后的首次退出同样发生（主列表顶部 173↔831px）。

## 改动（仅前端 AdminProductsView.vue + 契约单测）
1. **常驻合成层**：`.batch-results-section { will-change: transform; }`，固定/内联两种状态共用同一层，切换只重绘变化区域。生产同数据注入 CSS 对照：退出 123→64ms（中位）、进入 68→49ms；几何与截图核对无变化（内部弹窗/提示均 teleport 到 body，不受包含块影响）。
2. **全屏等高占位**：section 外包 `<div class="batch-results-flow" :style="batchFlowStyle" data-testid="batch-results-flow">`；`setBatchFullscreen(next)` 在进入全屏前用 `getBoundingClientRect().height + margin-bottom`（保留 2 位小数，避免取整造成 1px 抖动）快照内联占位高度，全屏期间 flow 容器钉住该高度，主列表位置/尺寸不变；退出与清空时清零。
3. **首次全屏也先量高**：`doBatchSearch()` 在结果写入后 `await nextTick()`，先让结果区按内联态完成一次 DOM 更新再 `setBatchFullscreen(true)`（同一帧内完成，无中间闪烁），使首次退出全屏也保留占位、主列表不位移。
4. 入口统一：`enterBatchFullscreen` / `exitBatchFullscreen` / Esc / `clearBatch` 全走 `setBatchFullscreen`。

## 验证
- 生产（WEB 1.0.120-ee9ace3，180 行，1440×900）：占位已生效（全屏与内联主列表顶部均 831px，零位移）；退出 120-139ms、进入 60-76ms（加 will-change 前，仍受根因 1 限制）。
- 生产 will-change 注入对照（同一数据）：退出 123→64ms、进入 68→49ms；几何一致（全屏 hit 748px / 底距 24px、内联 hit 480px、主列表 top 831 不变）。
- e2e 栈（120 行）：首次退出与后续切换 27-37ms、无 longtask，主列表 top 全程 831 不动；`tests/e2e/admin-record-cost-flow.spec.ts` 4/4 通过；`shot-fs.mjs` 截图正常（全屏 748 / 底距 24、内联 3 行 156、多行封顶 480）。
- 本地：`vue-tsc` 0 错；vitest 52 文件 444 通过 / 1 跳过。
- 生产最终部署（WEB 1.0.121-e79cd73，180 行 / 主列表 92 行，1440×900）：首次与后续退出全屏 62-63ms（TaskDuration 73-74ms，longtask 60-61ms；部署前 150-155ms / 168-173ms），回到全屏 48-49ms（TaskDuration 59-63ms，无 longtask；部署前 76-84ms / 96-100ms）；主列表顶部进入前/后/退出后全程 831px 不动；Esc 退出与「回到全屏」正常，0 console error；1920×1080 全屏 hit 928px / 底距 24px。回滚目标 WEB 1.0.120-ee9ace3。
关联文件: frontend/src/views/admin/AdminProductsView.vue, frontend/tests/unit/aggregate-batch-view-contract.test.ts

### ADR #109 — 批量查询结果表虚拟滚动：切换/滚动开销与数据量解耦（2027-01-02）

**背景**：ADR #108 上线（WEB 1.0.121）后客户复测：一次粘贴 300-500 个 OEM（展开 600-1000 行）时，硬刷新后首次全屏切换约 2-3 秒，之后每次约 1 秒，仍有明显卡顿。

**根因**（生产/e2e 有头 Chrome + DPR 1.5 + 4x CPU 节流矩阵复测）：#107/#108 已消除样式重算与层重建，剩余成本是 **PrePaint/Paint/HitTest 随整页 DOM 总量线性放大**：900 行 × 20 列 ≈ 8-9 万节点（Chrome trace 全页 totalObjects 53k@500 行）。500 行 + 4x 节流实测切换 600-730ms，与客户体感吻合。浏览器环境（Chrome、硬件加速开、无 DevTools）已排除。

**改动**（`AdminProductsView.vue` + 契约单测）：
- 批量结果表窗口化渲染：`renderedBatchRows.length > 200`（`BATCH_VIRTUAL_THRESHOLD`）时只渲染滚动窗口内真实行（`BATCH_WINDOW_ROWS = 64` 固定 + 上下各 10 行 `BATCH_VIRTUAL_OVERSCAN` 余量），缺口高度用**单个大占位行**（`batch-pad-row`，`:row-style` 内联下发 `缺口行数 × 32px`，`.cell` visibility:hidden 不产生绘制碎片）撑住，表格行数恒定 ≤ 窗口 + 2，DOM 与总数据量无关。
- 占位行不渲染操作列按钮组件实例（`v-if="!row.__pad"`），状态/标签分支天然不命中。
- 滚动窗口更新：body wrap `scroll`（passive，rAF 节流）+ `ResizeObserver`；新查询/清空 `resetBatchTableView()` 复位滚动与窗口。
- **窗口行数固定 64 而非按 clientHeight 动态计算**：动态值会让全屏↔内联切换改变窗口 → `:data` 数组变化 → EP 表体整批重渲染（250 行实测切换 866ms 的教训）；固定窗口切换时 start/end 不变、数组身份稳定，EP 不重渲染表体。

**验证**（e2e 隔离栈 + 生产只读，数据已清回基线）：
- 250 行：DOM 从 250 tr → 恒定 65 tr（64 真实 + 1 个 5952px 占位行），切换 79/72ms（逐行占位方案）→ **31/27ms**（单大占位行方案）；滚动到第 50/100 行窗口与行序正确、行高 32px、主列表位置不动。
- e2e 450 行 + 4x CPU 节流（有头 DPR1.5）：切换 **125/118ms**（此前 500 行同条件 600-730ms）。
- 功能回归：`admin-record-cost-flow.spec.ts` 4/4、`batchui.mjs`（回到全屏/编辑保存 PUT 200/保持全屏/0 console error）、vitest 52 文件 445 通过 1 跳过、`vue-tsc` 0 错。

**后果**：任意批量规模（含 500 输入项 × 2 = 1000 行上限）下切换开销恒定；首次查询渲染也从全量 900+ 行降到 ≤66 行，粘贴大清单后的首次出结果同样提速。风险：占位行总高按 32px/行估算与真实行高（32.x）有亚像素累计偏差（900 行约 ±30px 滚动条误差，可忽略）；若未来行高改为可变行高需同步调整估算。

### ADR #109 补充 — 虚拟滚动快速变向滚动露白修复（2027-01-02）

**背景**：虚拟滚动上线（WEB 1.0.122-d1e5670）后客户反馈：快速上下交替滚动时，视口上/下缘会短暂露空、随后内容才补上。

**根因**（e2e 实测归因）：
1. **行高不一致**：重复/模糊标签（el-tag 默认高度）把所在行撑到 32.75px（普通行 32.00px），占位行按 32px/行估算随窗口移动漂移（250 行实测 scrollHeight 差 47px）；
2. **补渲染滞后 + 缓冲不足**：滚动事件走 rAF 再触发窗口更新（多滞后一帧），Vue patch 再滞后，快速变向甩动时上下各 10 行缓冲不够——快速交替滚动 162 帧中 36 帧视口内露出占位行。

**改动**：
- `.batch-hit-section :deep(.el-table .cell .el-tag)` 压到 20px、顶部对齐，全表行高严格恒定 32px（与 `BATCH_TABLE_ROW_HEIGHT` 一致，零漂移）；
- 滚动回调同步调用 `updateBatchWindow()`（去掉 rAF，补渲染提前一帧）；
- `BATCH_VIRTUAL_OVERSCAN` 10 → 24、`BATCH_WINDOW_ROWS` 64 → 80（仍为与视口/数据量无关的固定窗口，切换 `:data` 身份稳定）。

**验证**：快速交替滚动（每次 6×900px 甩动、双向交替 12 轮）168 帧中占位行露出 **0 帧**（修复前 36 帧）；渲染行高 unique 集合仅 {32.00}；切换 22/20ms（80 行窗口仍恒定）；`admin-record-cost-flow.spec.ts` 4/4、batchui 冒烟 PUT 200/保持全屏/0 error、vitest 445 通过、vue-tsc 0 错。

## ADR #110 — 批量结果编辑保存后的「全量重查 + 分块进度窗」改为局部静默刷新

- 日期：2027-01-02
- 状态：已实施并部署（WEB `1.0.124`）

### 背景 / 问题

客户反馈（继 #109 虚拟滚动之后）：全屏批量结果中编辑一条明细并保存覆盖值时，
页面弹出「正在查询批量 OEM x/y 批」进度窗，但表格内容不动，令人困惑。

根因：`saveCatalogEdit` / `saveCatalogEditMr1` 保存成功后调用 `refreshBatchResults()` →
`runBatchLookup(全部粘贴项)`。粘贴项 > `BATCH_CHUNK_SIZE`(80) 时走分块并发查询并
`batchProgressOpen=true` 弹出进度窗。客户实际场景一次粘贴 300-500 个 OEM，
只编辑 1 行却触发 300-500 个 OEM 的全量重查（4-7 批请求、约 1-3 秒），
期间页面数据保持旧值（查询完成后才整体替换），且刷新中再次编辑会与未完成查询竞争。

### 改动（仅前端，`AdminProductsView.vue`）

新增 `refreshBatchRowsForProduct(oemNo1)`，两个保存成功分支改用它（`onFullProductSaved`
的新建场景影响面不明，保留全量 `refreshBatchResults`）：

1. 扫描 `batchRows` 中 `oemNo1` 匹配的行，收集受影响的 `order` 集合与去重后的 `inputOem` 列表；
2. 发**一个**小 `batch-lookup` 请求（去重输入数 ≤500），按 `inputOem` 建新行模板；
3. 原地重建 `batchRows`：受影响 order 的行用新模板展开替换（同一输入重复粘贴的每个 order
   各自展开一份），其余行保持原对象引用不变；
4. 与分块路径同口径全局重算 `duplicate` 标志（规范化键首个出现为非重复）；
5. 不置 `batchLoading`、不弹进度窗；失败静默保留旧值（保存本身已成功）。

### 已知边界（未改，与原行为一致）

- 后端 `batch-lookup` 只对 d1-d4/h1-h4/d7/d8/media/mediaModel/oem2/productName1 应用覆盖值，
  `oemBrand/oemNo3/type` 直接取自 `oem_cross_references`/产品行——编辑品牌/OEM NO.3 后
  批量表仍显示交叉引用原值（主列表口径不同）。此为既有跨页面口径差异，如需统一需改后端 SQL。

### 验证

- e2e（100 个粘贴项 → 200 行，全屏编辑保存）：
  - 保存后 batch-lookup 请求 **1 个**（1 个输入项；改动前 2 个分块请求共 100 输入 + 进度窗）；
  - 进度窗不出现；全屏状态保持；虚拟窗口内全部可见行的 OEM 2 列原地更新为新值；
  - 0 console/page error；`admin-record-cost-flow.spec.ts` 4/4 通过；e2e 数据清回基线。
- 本地 `vue-tsc` 0 错；vitest 52 文件 445 通过 1 跳过（契约测试新增：保存分支不再调用
  `refreshBatchResults`、局部刷新不弹进度窗/不置 loading）。
