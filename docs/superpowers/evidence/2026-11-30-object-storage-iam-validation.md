# 对象存储最小权限验证（2026-11-30）

## 代码权限面

- `MinioStorage.UploadAsync` 先调用 `BucketExistsAsync`，不存在时会尝试 `MakeBucketAsync`，随后执行 `PutObjectAsync`。
- `GetAsync` 执行 `GetObjectAsync`；`ExistsAsync` 执行 `StatObjectAsync`；`DeleteAsync` 执行 `RemoveObjectAsync`。
- `GetUrl` / `GetPresignedUrlAsync` 只在客户端生成签名 URL；之后对象 GET 由使用 URL 的客户端执行。
- `ListAsync` 使用递归对象枚举；当前代码调用方是 `cleanup-orphan-images` 运维 CLI。该 CLI 比较数据库引用后才会按前缀删除对象。
- 后台存储配置 `/test` 端点独立执行探针 PUT、GET、DELETE。

## 隔离验证

在临时 Docker 网络内启动无持久卷 MinIO，使用本次生成的随机凭据和两个临时桶。验证后删除了临时 MinIO 容器、管理客户端容器和网络；没有接触生产容器、生产数据库、R2、正式桶、正式凭据或 Cloudflare 配置。

候选策略只允许：

- `s3:ListBucket`，资源限定为目标桶 ARN；
- `s3:GetObject`、`s3:PutObject`、`s3:DeleteObject`，资源限定为目标桶对象 ARN（`bucket/*`）。

结果：目标桶的列举、桶信息检查、对象 PUT、HEAD/Stat、GET 和 DELETE 均成功；对另一个桶的列举和 PUT 被拒绝。验证通过。未授权 `s3:CreateBucket`，测试桶由隔离管理员预先创建；如果应用配置的桶不存在，当前 `UploadAsync` 的自动建桶分支会失败，因此部署时必须先由运维创建桶。

本验证证明 MinIO 上该策略的作用边界，不等于 Cloudflare R2 的实测，也没有用 SakuraFilter API/Minio SDK 完整执行端到端验收。API 活动 provider 为 R2 的既有证据见 `2026-11-16-runtime-boundary.md`；要闭合实际生产存储验收，仍需独立 R2 测试桶/前缀及专用凭据，禁止对正式桶写探针。

## 凭据失败关闭修复

发现 `SakuraFilter.Cli` 孤儿图片清理命令在 MinIO/R2/OSS 凭据缺失时使用 `minioadmin` 作为默认访问密钥和秘密。已移除此默认值；现在任一凭据为空时在连接数据库或存储前以错误码退出，并提示对应配置项/命令行参数。回归测试覆盖 MinIO、R2、OSS 三种 provider；修复前测试复现了命令继续运行并尝试连接数据库，修复后 3 个用例通过。

## 上线结论

本项最小权限与 CLI 缺省凭据风险已收敛，但生产仍 **NO-GO**：R2 独立验收、镜像漏洞治理、Compose 来源与回滚兼容、备份恢复和受控验收等退出条件仍需分别闭环。
