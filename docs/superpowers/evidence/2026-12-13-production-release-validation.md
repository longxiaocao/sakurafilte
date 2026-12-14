# 生产发布后复核证据（2026-12-13）

> 作用：取代 `docs/superpowers/plans/2026-12-07-release-draft.md` 第 3/6 节的发布前 NO-GO 口径。
> 口径原则：**只把有可复核实证的项写成闭环**；没有留证的运维项如实列为“未留证/未复核”，不以本机健康探针代替。

## 0. 最新部署更新（2026-12-14，P0 修复）

> 本文件 1–6 节是 2026-12-13 的历史快照；以下为 12-14 的最新事实，优先级更高。

- **生产 revision 已升级至 `2102f459a47c7cf74015c58957664389fb3fae16`**，`deploy-prod.sh` 默认安全模式重跑成功（EXIT=0，9/9 全过）。
- **修复内容（P0）**：公开聚合搜索按机型类型过滤时，带空格的机型类型（如 `Crawler tractor`）点击返回 0 条。根因是 `NormalizeText` 把参数去空格变成 `crawlertractor`，而 SQL 只对列做 `lower()`（保留空格 `crawler tractor`），等值比较恒不成立。450 个机型类型中 **294 个带空格**全部受影响。
- **改动范围**：`backend/src/SakuraFilter.Api/Endpoints/PublicOemCatalogEndpoints.cs`（列归一化与参数同口径：`regexp_replace(lower(col),'[^[:alnum:]]','','g')`）+ 对应契约测试。无 DB 变更、无前端变更。
- **验证**：Api 测试 872 passed / 5 skipped / 0 failed；生产浏览器实测 `Crawler tractor=212`、`Combine harvester=724`、`Tractor=2719`（修复前带空格类型全部为 0）；`/health/ready` 200、业务探针通过。
- **部署插曲**：首次部署因 Alpine 源 `apk upgrade` I/O error 在 [3/9] 构建阶段失败（网络抖动，非代码问题，旧服务未受影响）；源恢复后单独重建 web 镜像并重跑部署成功。日志：`F:/sakura-analysis-20261207/deploy-p0-machine-name-20261214{,-retry}.log`。

## 0b. 全量复查与回归测试补全（2026-12-14 续）

> 针对"逐一复查所有机型类型、补足用户随手能测出但测试漏掉的 bug"的要求。结论：**无新增遗漏**；同类缺陷已用双层测试锁定。

- **全量复查（生产库实证）**：450 个启用机型类型全部有产品关联（0 个零产品）；修复后 `regexp_replace(lower(machine_name),'[^[:alnum:]]','','g')` 口径下 **450/450 全部命中**。294 个含空格、5 个含连字符类型均正常。
- **其他过滤维度复查**：5 个 `machineCategory` 分类值全小写无空格、与前端映射一致；10 个产品类型标签（type 短码）与库归一化值一致；`machineModel`/`modelName`/`machineBrand`/`oemBrand` 等含空格/点号字段用真实存在值验证归一化口径正确。此前 2 个"0 结果"是测试值本身在库中不存在（`CASE IH`、`T 7 230` 在 `model_name` 列无记录），属正确行为非 bug。
- **回归测试补全（提交 `4617388`）**：
  1. 集成测试 `PublicOemCatalogSearchIntegrationTests.SearchByMachineNameWithSpacesMatchesNormalizedVariants`：真实隔离库插入带空格机型类型，断言原值/大小写变体/空格去符号变体均命中、disabled 不命中。CI 的 `Category=Integration` job 会跑到它（类级 `[Trait("Category","Integration")]`）。
  2. Functional 审计 `machine-type-filter-audit.spec.ts`：走真实活栈，从目录取带空格类型抽样 12 个逐一搜索断言 `total>0`；已加入 `frontend-audit-regression.yml` 只读审计清单。
- **验证**：集成测试类 8/8 通过（隔离库 `sakurafilter_int_tests`，本地用 EF+SQL migrations 重建）；新增审计 + i18n/viewport/ops-tab 审计本地 6/6 通过；门禁 run `49226464874`（含新审计）success；CI/E2E/docker 在 `4617388` 全 success。
- **过程说明（环境性失败，非缺陷）**：门禁 run `49222198603` 曾因 Guard 步骤失败（`backend=0`）——排查中我停掉了本机 5148 dev API（为跑 EF migration 解锁 DLL），而门禁的审计链路依赖 5148（从当前源码运行的 dev API，含最新修复，连有数据的 `spike_test_v3`）。已恢复 5148（当前 Release DLL + spike_test_v3），门禁重跑成功。注意区分：perf 容器后端在 25148（4 天前镜像，不含本轮修复），**不能**替代 5148 供此类审计使用。

## 0c. 命中可见性修复（2026-12-14 续，用户走查第 3 项）

> 问题不是数据缺失，而是**信息架构缺陷**：搜索命中的品牌没有在结果里出现，客户据此判定"这站没收录"。

- **现象（生产实证）**：搜 `PIUSI` 返回 24 条；结果卡片只显示产品名，点进详情标题是 `CIMTEK` / `LURO`，`PIUSI` 只出现在页面最底部「替代 OEM」表格里（`DAR 12832 Z` 有 11 条交叉引用，PIUSI 排第 8）。
- **根因**：卡片/详情只表达「产品身份」，完全缺失「命中依据」——`oemList` 后端一直返回，但前端从未渲染；详情顶部品牌取 `crossReferences[0]`（常是别的品牌）。
- **修复（不改标题，另立一层"命中依据"）**：
  1. 后端 `POST /api/public/oem-catalog/search` 每个 hit 新增 `matches[]`（field/label/value/query）与 `crossReferenceCount`。计算在 C# 页内对已取回的 `oemList`/`machineList` 做字符串判断（≤100 行/页），**零新增 SQL、零新增往返**；口径与 SQL 同源（`NormalizeLoose` = `regexp_replace(lower(col),'[^[:alnum:]]','','g')`）。
  2. 结果卡片在名称下方新增命中条（`命中 OEM Brand PIUSI` + `共 N 条交叉引用`）；旧 API 降级时前端用 `utils/search-match.ts` 同口径本地兜底，降级不会退化成"没有命中提示"的列表。
  3. 详情页 Hero 标题下方新增来路横幅「“PIUSI” 命中本条 OEM Brand：PIUSI · 全部 N 条」；跳转时把查询上下文写入 URL（`?oemBrand=PIUSI`），刷新/分享后仍可复现。标题保持不变——同一产品被 7 个品牌搜到，标题跟着变会让分享链接与 canonical/SEO 漂移。
  4. 替代 OEM 表格：命中行置顶（稳定排序）并打「你搜索的」标记。
  5. P1 联想：候选项右侧标出来源字段（`OEM Brand`），选中即触发搜索（`@select` 显式调用，避免重复点击同一候选时 watch 不触发导致"点了没反应"）；8 字段变化同步 URL。
- **顺手修（同一条链路上客户可见）**：产品名缺失时详情标题回退为 OEM 编号（全库约 13% 产品无名称候选，原实现渲染成一条 `—`）；副标题在回退时不再重复同一编号。
- **验证（真实数据，`spike_test_v3`）**：
  - 后端实测：`oemBrand=PIUSI` → 24 条，首条 `DAR 12832 Z` 的 `matches` = `oemBrand/PIUSI`（其 `oemList[0]` 是 ALGI，证明命中的是非首条引用）；`oemBrand=UMWELT TECHNIK 99` → 1 条且回填正确。
  - 浏览器实测（Playwright + 真实 API）：6/6 卡片显示命中条；详情横幅与表格标记齐备；联想下拉显示 `UMWELT TECHNIK 99 / OEM Brand`，选中后自动搜索（`total=1`，URL 同步 `oemBrand=UMWELT+TECHNIK+99`）；控制台零错误。
  - 集成测试：`PublicOemCatalogSearchIntegrationTests` 9/9（新增 `SearchReturnsMatchedCrossReferenceBrandInHit`，覆盖品牌字段/关键词/`oemNo3` 三条通路 + 非首条引用）；前端单测 366 passed（新增 `search-match.test.ts` 19 条）；新增 functional 审计 `search-match-visibility.spec.ts` 2/2 通过并加入 `frontend-audit-regression.yml` 只读清单。
- **部署状态**：仅代码与测试就绪，**尚未重新部署生产**（生产仍为 `2102f45`）。

## 0d. 夜间收口：部署落地 + 用户路径巡检 + 联搜一致性闸门（2026-12-15 凌晨）

> 目标：客户视角把「随手一点就能发现的问题」一次清完，并把这类缺陷变成门禁能力，而不是每次靠用户手测。

### 0d.1 部署落地（revision `4f27b05`）

- 生产镜像：`sakurafilter-api:1.0.62-c0734c3` / `sakurafilter-web:1.0.70-c0734c3`，两容器 `org.opencontainers.image.revision` = `4f27b050e3c8979e6f98ce682f906397af470f52`。
- 备份 `_backups/sakurafilter_20261215_001052.dump`（224M）+ R2 副本；EF 迁移完成、SQL 应用 0 / 跳过 51、`__sakura_migrations` 51/51、schema 闸门通过；`/health/ready` 与业务探针通过。
- **构建阻塞与修复**：`nginx` runtime 的 `apk upgrade` 报 `Refusing to use untrusted repository indexes: I/O error`（282s/310s）。最小复现（`alpine:3.24` + 同 RUN）排除项目因素：buildkit bridge 224s 失败、`--network host` 827s 失败、清空代理变量 320s 失败；同一镜像 `docker run` 内 apk 正常，同机 `mirrors.aliyun.com` 84s 成功 → `dl-cdn.alpinelinux.org` 在本机出网链路不可用。改为官方源优先、失败回退 aliyun 源重试（提交 `4f27b05`），包仍由镜像内 Alpine 公钥验签；回退仍失败则继续中止发布，不产出缺安全更新的运行时镜像。compose 的 `build.network/entitlements` 方案未生效（buildx 仍要求 `--allow=network.host`），已回滚。

### 0d.2 客户视角巡检结论（生产真实数据 + Playwright）

| 检查项 | 结果 |
|---|---|
| 首页 / 关于 / 新闻 / 联系 / 演示 / 改密 / 404 | 无 `undefined`/`NaN`/`null`/未翻译 key，控制台 0 错误 |
| 品牌搜索卡片命中条 | 24 条结果齐备，命中条含品牌与交叉引用数 |
| 加载更多 | 6 → 12 张，后端 4 页 24 条 key 全不重复 |
| 机型目录点击（`Agriculture 640`） | 6 张结果，链路可用；移动端有 `lg:hidden` 折叠目录兜底 |
| 联想候选 → 选中即搜 | `UMWELT TECHNIK 99 / OEM Brand`，选中后自动搜索 `total=1` |
| 加入对比 → 浮动栏 → 抽屉 | 正常（`OEM 目录对比 1/6`，字段表完整） |
| 零交叉引用详情（`0H56617`） | 空态提示正常，无破表 |
| 英文界面 | `html.lang=en-US`，无原始 i18n key |
| 移动端 390×844 | 无横向溢出 |

**本轮发现并修复的可见缺陷**：
1. 详情副标题在 `oem2` 为空时渲染成 `— · 000312000`（生产实测命中）→ 抽为 `utils/product-hero-subtitle.ts` 纯函数：空白段丢弃、相邻重复段去重、全空返回单一 `—`，并补 6 条单测。
2. 英文「查询替代」按钮显示 `All 1`（缺名词、单复数不自然）→ 改为 `Cross refs: {count}`。
3. 加载更多按 `key` 去重 + `reachedEnd` 闩锁：翻页期间后台 ETL 重排会让旧偏移重复返回同一条，原实现会渲染重复卡片且 `results.length < total` 永远为真（无限加载）。

### 0d.3 新增门禁能力：联想 ↔ 搜索一致性

- 新增 `frontend/tests/functional/typeahead-search-consistency.spec.ts`：7 个可用字段（`oemNo2` 前端已禁用联想）各取真实候选，按同字段搜索断言 `total > 0`；失败信息会标出该值是否**仍在**联想结果中，便于区分数据竞态与真实口径不一致。
- 实测：70 个候选 0 命中缺失（生产数据）；门禁套件 5/5 通过（含 `machine-type-filter-audit`、`search-match-visibility` 3 条）。
- 扩展 `search-match-visibility.spec.ts` 第 3 条：**卡片与详情页产品字段必须一致**（新增 `card-oem/card-name1/card-name2` 与 `spec-product-name-1/2` 锚点），把用户"卡片和详情显示不一样，是不是坏了"的疑问变成断言。

### 0d.4 未纳入本轮 / 需用户决策

- **后台登录未验证**：生产 `admin` 凭据与已轮换状态未确认（用户明确"密码后期改"），为避免触发登录失败锁定（阈值 3 次），本轮跳过后台 UI 巡检。
- **R2 51 个孤儿对象**：审计脚本已就绪，删除需用户显式授权。
- **1M 行压测**：受本机内存限制未跑；`Perf Regression` 工作流在 `0e37fe4` 上为 success。


## 1. 运行版本与代码范围（2026-12-13 快照）

| 项 | 实测值 / 证据 |
|---|---|
| 生产 revision | `2c2d3df691ba423597299002fb983d1a807f18de`（上一会话 `deploy-prod.sh` 默认安全模式部署成功，EXIT=0）；**已于 2026-12-14 升级至 `2102f45`，见第 0 节** |
| 其后提交 | `6408a46`（6 条 HIGH 数据修复）、`5a1c0c2`（E2E 防抖竞态）、`9739cc6`（备份 --help / SEO TLS / perf 注释口径） |
| 运行时代码是否变化 | 否。`git diff --name-status 2c2d3df..HEAD` 仅含 `.github/workflows/perf-regression.yml`、E2E spec、`scripts/*.sh`/`*.sql`/`*.ps1`、`spike-test/_verify_sitemap_urls.py`；无 `backend/src`、无 `frontend/src`，因此无需重部署 |
| 工作树 | 本次评估开始时 `master...origin/master` 无差异（后续仅新增 CI/文档/测试注释改动） |

## 2. CI 证据（GitHub Actions 实跑）

| 工作流 | 运行 ID | revision | 结论 |
|---|---|---|---|
| CI | 48353702409 | 2c2d3df | success |
| docker | 48353703471 | 2c2d3df | success |
| E2E Tests | 48353702360 | 2c2d3df | success |
| Perf Regression | 48525022782 | 2c2d3df | success |
| CI / docker / E2E | 48562096388 / 48562096346 / 48562096293 | 9739cc6 | success |
| Perf Regression | 48774431244、48970877630 | 9739cc6 | success（连续两次） |
| CI / docker / E2E | 49080787325 / 49080787386 / 49080787328 | e374dc9 | success |
| Frontend Audit Regression | 49080787601、49080792617 | e374dc9 | success（push 触发 + 手动触发各一次） |
| Perf Regression（含新缓存覆盖率闸门） | 49106640205 | 49f4e70 | success；48,733 产品 / 50,000 容量 = 102.6%；search c100 P95 88.5ms（红线 200ms），typeahead 最大 P95 1.3ms（红线 100ms） |

## 3. 本次现场只读复核（2026-12-13）

| 项目 | 命令 | 结果 |
|---|---|---|
| 生产健康探针 | `curl -k https://localhost/health/ready` | HTTP 200；`status=healthy`；postgres / meili / fallback / backgroundServices 全部 `healthy=true`，`stale=[]` |
| sitemap 全量 URL | `python spike-test/_verify_sitemap_urls.py --all --base https://localhost --insecure` | 索引 1 个分片，48,546 条 URL；200=48,546，非 200=0，可用率 100% |
| 前端深度审计 | `npx playwright test`（i18n CJK / 移动视口 / 运维 lazy tab / deep-flow，perf 栈 5175+5148） | **39 passed / 0 failed**，耗时约 2.5 分钟 |

> TLS 说明：本站为自签证书，`--insecure` 仅用于本地/检验环境复核；公网受信证书链未在本仓库留证。

## 4. 数据修复复核（上一会话已执行，本次未重跑写操作）

- 38 条 `others` 产品中，仅 6 条 HIGH 置信度按候选品类写入：`4004953`、`FW6.100-0.33`、`AVF022V002PVJ`、`9611-00-4H`、`42946`、`FM425TB200`。
- 写入 `search_index_pending` 后 Meili 6/6 同步完成；sitemap 当时全量 48,733/48,733 为 200（本次复核为 48,546/48,546，口径随时点数据变化）。
- 其余 32 条 MEDIUM/LOW 保持 `others`，原因是品牌品类分布置信度不足，自动改类会引入错误数据。清单见 `F:/sakura-analysis-20261207/unclassified-products-2026-12-08.review.csv`。

## 5. 发布前 9 项门槛的当前状态（不美化）

| # | 原门槛 | 当前状态 | 依据 / 缺口 |
|---|---|---|---|
| 1 | 源码提交与 revision 对齐 | **已闭环** | `2c2d3df` 已提交且 CI/docker/E2E 全绿；工作树干净 |
| 2 | PowerShell 7 / schema 闸门 | **已闭环** | `deploy-prod.sh` 默认安全模式成功；schema 51/51、健康探针通过（上一会话记录） |
| 3 | 独立 R2 测试桶 + 专用凭据 | **部分** | 已用只读 SigV4 列举验证生产桶连通性（`products/` 前缀 51 个对象），凭据取自运行容器且未打印；仓库/运行态均无独立测试桶与专用凭据，PUT/HEAD/DELETE 仍未在独立资源验证 |
| 4 | 受信 TLS 证书 | **部分** | 自签 HTTPS 200 已复核；公网受信证书链/SAN 未留证 |
| 5 | 网络边界 | **Docker 绑定层已闭环** | `docker ps` 实测：生产只有 `sakura-web` 绑 `0.0.0.0:80/443`；`sakura-api`/`sakura-postgres`/`sakura-meili`/`sakura-minio` 无宿主端口；`sakura-grafana`=`127.0.0.1:3100`、`sakura-prometheus`=`127.0.0.1:9090`。宿主机外部路径/防火墙仍需运维确认 |
| 6 | 备份恢复与 RTO | **部分** | 发布前强制备份已完成；隔离环境真实恢复计时/RTO 未在仓库留证 |
| 7 | 凭据轮换生效 | **机制已验证，生产轮换未执行** | 隔离 perf 库 `rotate-token --dry-run` 成功读取状态、校验新 token 并预览，不写 DB；生产轮换按用户要求后期执行 |
| 8 | Compose 权威来源 | **部分** | 部署脚本已收口为 Web-only API-only，dry-run 只重建目标服务；历史 orphan/网络卷警告仍需运维解释 |
| 9 | 发布授权与观察期 | **部分** | 上一会话已获授权并执行；30 分钟以上错误率/P95 观察结论未形成正式记录 |

**结论**：技术侧发布已闭环并可复核；#5 的 Docker 绑定层已实测闭环，#3/#7 已部分验证，剩余部分属于外部资源与运维流程，不能由代码仓库单独闭环。正式交付外部客户前，应由运维按上表补证，不应把本文件的“可运行”误读为“全部运维门槛已解除”。

## 6. 仍需观察 / 后续工作

0. **安全事件（本轮新增，需运维处理）**：新门禁首次手动运行 `49080199653` 在 Guard 步骤失败，日志的 step env 区块曾明文显示 `ADMIN_PWD`。根因是凭据写入 `GITHUB_ENV` 时未注册 mask；已在读取步骤加入 `::add-mask::`，并在复跑 `49080792617` 的日志中确认显示为 `***`。但旧运行日志仍保留明文，**建议轮换该 admin 密码并同步 `.env.prod` 与所有消费者**。同时该次失败还暴露 Windows PowerShell 5.1 按 ANSI 读取 UTF-8 脚本导致中文消息解析失败，已把所有内联脚本改为 ASCII。
1. 新门禁 `frontend-audit-regression.yml` 已跑通：push 触发 `49080787601`、手动触发 `49080792617` 均 success；密码取自 runner 本地 `F:/sakurafilter-real/.env.prod`，入仓脚本不硬编码；若文件缺失会明确失败而非假绿。
2. 1M 规模性能：`docs/perf-regression-gate.md` 明确当前门控仅 22K/48K 同量级；已在 Perf Regression 增加 `EnrichmentCache coverage gate`（本地实测 48,733 产品 / 50,000 容量 = 102.6%，不足 100% 直接失败），避免扩容时静默劣化。公开搜索受 Meili 1,000 命中上限保护，深翻页不会到 OFFSET=500,000；1M 仍需真实数据专项压测，代码层面没有可信的“100 倍”优化。
3. 32 条 MEDIUM/LOW 未分类产品：业务判定后再写库，不自动批量改类（本轮按用户要求暂缓）。
4. R2 孤儿对象现状已确认：生产桶 `products/` 前缀 51 个对象；生产库三张图片引用表（`public.product_images`、`public.products`、`catalog.oem_product_images`）均为 0 行，按 CLI 口径 51 个全部零引用（历史文档写的 34 已过时）。本轮只做只读列举，**未删除任何对象**；删除需明确授权并保留清单。

## 7. 复现命令（只读）

```bash
# 健康
curl -k https://localhost/health/ready

# sitemap 全量
python spike-test/_verify_sitemap_urls.py --all --base https://localhost --insecure

# 前端深度审计（需活栈 + ADMIN_PWD）
cd frontend
ADMIN_PWD='<perf-admin-password>' BASE_URL=http://localhost:5175 BACKEND_URL=http://localhost:5148 \
  npx playwright test \
  tests/functional/i18n-cjk-leak-audit.spec.ts \
  tests/functional/mobile-viewport-audit.spec.ts \
  tests/functional/ops-tab-audit.spec.ts \
  tests/e2e/deep-flow.spec.ts --project=chromium --reporter=line

# R2 孤儿对象只读审计（凭据从 R2__* 环境变量读取，不打印）
docker exec sakura-postgres psql -U postgres -d sakurafilter -tAc \
  "SELECT image_key FROM product_images WHERE image_key IS NOT NULL
   UNION SELECT image_key FROM products WHERE image_key IS NOT NULL
   UNION SELECT image_key FROM catalog.oem_product_images WHERE image_key IS NOT NULL" > /tmp/db_keys.txt
python spike-test/r2_orphan_audit.py --db-keys /tmp/db_keys.txt --prefix products/

# 轮换机制演练（隔离 perf 库，不写入）
dotnet backend/src/SakuraFilter.Cli/bin/Release/net8.0/SakuraFilter.Cli.dll \
  rotate-token --new '<dummy-token-32chars-up>' --old '<old-dummy>' --by audit --dry-run
```
