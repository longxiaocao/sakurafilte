# 隔离 PostgreSQL 集成测试

集成测试会清理并重建测试数据，只能连接独立的 `sakurafilter_int_tests` 数据库，禁止使用生产库：

```powershell
.\scripts\test-integration.ps1 -ConnectionString "Host=localhost;Port=5432;Database=sakurafilter_int_tests;Username=postgres;Password=<test-password>"
```

脚本会在执行测试前拒绝缺少 `Database=sakurafilter_int_tests` 的连接串，并拒绝 `Database=sakurafilter`。
