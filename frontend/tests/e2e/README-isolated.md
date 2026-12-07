# 写入型专项 E2E 运行约定

`real-auth-security`、`real-optimistic-lock`、`real-etl-flow`、`real-dict-reorder` 和
`real-meili-failover` 会创建、修改或删除数据，或停止搜索服务。它们禁止直接连接生产环境。

运行前必须显式提供：

```powershell
$env:TEST_ENV = "isolated"
$env:E2E_MUTATION_TESTS = "1"
$env:BASE_URL = "http://localhost:<测试前端端口>"
$env:BACKEND_URL = "http://localhost:<测试后端端口>"
$env:PG_TEST_CONNECTION_STRING = "Host=localhost;Port=<测试PG端口>;Database=sakurafilter_int_tests;Username=postgres;Password=..."
$env:PG_DB = "sakurafilter_int_tests"
$env:BACKEND_CONTAINER = "<docker inspect 可识别的隔离 API 容器 ID 或名称>"
$env:PG_CONTAINER = "<docker inspect 可识别的隔离 PostgreSQL 容器 ID 或名称>"
$env:MEILI_CONTAINER = "<独立测试Meili容器名>"
npx playwright test tests/e2e/real-auth-security.spec.ts
```

本仓库提供隔离编排覆盖文件，可按以下顺序启动：

```powershell
docker compose -p sakurafilter-e2e -f docker-compose.yml -f docker-compose.e2e.yml up -d --build
$env:TEST_ENV = "isolated"
$env:E2E_MUTATION_TESTS = "1"
$env:BASE_URL = "http://localhost:58080"
$env:E2E_FRONTEND_URL = "http://localhost:58080"
$env:BACKEND_URL = "http://localhost:55148"
$env:PG_DB = "sakurafilter_e2e"
$env:PG_TEST_CONNECTION_STRING = "Host=localhost;Port=55432;Database=sakurafilter_e2e;Username=postgres;Password=e2e-only-password"
$env:BACKEND_CONTAINER = (docker compose -p sakurafilter-e2e -f docker-compose.yml -f docker-compose.e2e.yml ps -q backend)
$env:PG_CONTAINER = (docker compose -p sakurafilter-e2e -f docker-compose.yml -f docker-compose.e2e.yml ps -q postgres)
$env:MEILI_CONTAINER = "sakurafilter-e2e-meilisearch-1"
```

如需额外运行“真实 `docker inspect` 隔离闸门”单测，在 `frontend/` 目录执行：

```powershell
$env:E2E_VALIDATE_DOCKER_ISOLATION = "1"
npx vitest run tests/unit/e2e-temporary-product.test.ts
```

该单测用 `E2E_FRONTEND_URL` 读取前端目标；Vitest 会把保留变量 `BASE_URL` 设为应用 base（通常是 `/`），不能直接用它做绝对 URL 验证。

测试完成后停止隔离栈：

```powershell
docker compose -p sakurafilter-e2e -f docker-compose.yml -f docker-compose.e2e.yml down
```

默认地址、生产容器名 `sakura-meili`/`meilisearch` 和生产数据库名会被环境闸门拒绝。
专项测试不应通过关闭生产限流来“适配”测试；应使用独立服务和单次登录复用 JWT。
