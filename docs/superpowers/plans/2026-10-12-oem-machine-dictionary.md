# OEM 机型字典 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task.

**Goal:** 将三个 OEM 附件生成的正式机型数据独立为目录字典，并停止使用旧测试机型字典。

**Architecture:** 在 `catalog` schema 建立按导入批次聚合的 OEM 机型字典；机型树服务生产环境优先读取新表，测试环境保留旧夹具回退。正式产品、交叉号和机型适配表不变，旧 `public.dict_machine` 在备份后清空。

**Tech Stack:** PostgreSQL 16、.NET 8 Minimal API、EF Core、Docker Compose。

**Spec:** `docs/superpowers/specs/2026-10-12-oem-machine-dictionary-design.md`

## Global Constraints

- OEM NO 1 是正式目录锚点，客户 MR.1 不参与本次生成。
- 不修改 `products`、`cross_references`、`machine_applications` 正式数据。
- 不触碰 `sakurafilter-perf-*` 容器。
- 生产数据变更前必须完成 pg_dump 备份。

### Task 1: 建立并填充 OEM 机型字典

- [x] 创建 `backend/migrations/042_oem_machine_dictionary.sql`。
- [x] 建立 `catalog.oem_machine_dictionary`、索引和幂等刷新函数。
- [x] 从批次 1 聚合 104,331 个品牌/型号组合。
- [x] 注册迁移记录。

### Task 2: 切换机型树读取源

- [x] 修改 `MachineDictService.GetTreeAsync`，生产 PostgreSQL 优先读取 OEM 字典。
- [x] 保留 InMemory/旧库回退，确保既有测试夹具可运行。
- [x] 运行后端构建与机型树测试。

### Task 3: 清理测试字典并部署

- [x] 备份生产库至 `_backups/`。
- [x] 确认 `machine_mr1_bindings` 为 0 后清空 `public.dict_machine`。
- [x] 构建并部署 API 镜像 `1.0.44-87ab3f0`。
- [x] 健康检查返回 HTTP 200。
