# 2026-12-04 SQL 迁移编号与执行顺序修复

## 根因

- 当前迁移约定要求三位数字前缀全局唯一，CI 会拒绝重号；CI 与 E2E 又直接按文件名字典序执行 SQL。
- 两个 OEM 目录索引迁移此前分别占用 `031`、`032`，与建表/依赖迁移重号。生产专用入口脚本虽通过特判补偿顺序，但无法补偿 CI/E2E，形成三个入口顺序不一致。
- 影响：CI 编号门禁失败；若跳过门禁，干净测试库可能先执行索引脚本而目标表尚未创建。

## 修复

- 将索引迁移顺延为 `050_oem_catalog_search_trgm_indexes.sql`、`051_oem_catalog_application_lookup_index.sql`。索引 SQL 内容未更改。
- 删除 `backend/migrations/run-migrations.sh` 与 `scripts/migrate.sh` 中 OEM 特殊排序分支，三类入口统一按全局唯一文件名执行。
- 扩展 `scripts/test-deploy-prod-scope.ps1`：读取迁移目录，验证编号全局唯一、OEM 迁移依赖顺序及无生产专用重排；保留原部署范围门禁。
- 测试先行：修订后的门禁在旧文件名下按预期失败并报 `031, 032` 重复；重命名与入口统一后通过。

## 验证

- `scripts/test-deploy-prod-scope.ps1`：通过，包含唯一编号和依赖字典序断言。
- 独立只读枚举：41 个 SQL 迁移文件的三位编号全局唯一；最后两个 OEM 索引迁移为 050/051，位于 049 品牌字典同步之后。
- Git Bash `-n scripts/migrate.sh` 与 `-n backend/migrations/run-migrations.sh`：均退出 0。
- 未执行 SQL 迁移；未修改生产或隔离恢复数据库、容器、凭据、R2、网络或卷。此前旧索引内容在隔离恢复库的执行/索引有效性验证仍按原记录，不将其描述为新生产迁移演练。

## 未完成关联风险

- 新目录产品与旧 `public.products` 表 ID 不能混用：隔离恢复库中 48,733 条 catalog 产品与旧表有 48,076 个相同 ID；这 48,076 个 ID 对应的规范化 OEM 键全部不同。公开搜索把 catalog ID 交给旧 ID 对比 API，是已由实际数据确认的错误映射风险。
- 公开搜索页的 featured 数据仍来自旧产品表，可能打开不到新目录详情。
- 隔离恢复副本存在 8,259 个 OEM3 别名映射到多个目录产品（共 22,518 个额外候选）。详情端点在别名冲突时返回 409，但应用分页端点对同一别名仍 `LIMIT 1`，存在静默选错产品的风险。
- 新增 ETL 浏览器 E2E 留下固定编号数据库夹具和 API 上传临时文件；暂停后恢复的用例在恢复前清除失败清理标志，恢复后失败可能残留后台 ETL。需收紧测试夹具清理和失败回收。
- 部署差异审查还发现产品文档仍建议对整份生产 Compose 执行 `up/down`，与 API/Web-only 发布脚本及分项目管理冲突；Nginx 证书仍是演练证书且部署探针跳过 TLS 校验；Meilisearch 候选 Dockerfile 未接入发布链；`max_connections` 检查失败只警告不阻断。
- 生产部署配置所有权、TLS、漏洞、R2、备份及候选 digest 等上线阻塞仍未关闭；生产维持 NO-GO。

## 工具

- CodeGraph context（无法解析当前变更；按 AGENTS 指令回退到精准源码/CI读取）。
- PowerShell、Git、`rg`、Git Bash、隔离恢复 PostgreSQL 只读查询、Docker inspect。
