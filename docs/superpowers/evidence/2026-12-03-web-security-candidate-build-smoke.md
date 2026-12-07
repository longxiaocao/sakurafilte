# 2026-12-03 Web 安全候选镜像构建与隔离冒烟验证

## 候选构建

- 来源为当前工作区的 `docker/Dockerfile.web`、`docker/nginx.conf` 和 `frontend/`；工作区相关文件存在未提交修改，因此这是 **dirty candidate**，不是干净发布构建。
- 构建命令：`docker build --file docker/Dockerfile.web --build-arg VCS_REF=1cac14f52a3baa598345ea8df7562332c37742e6-dirty-20261203 --tag sakurafilter-web:candidate-security-20261203 .`
- 构建成功；前端 `vue-tsc -b` 与 Vite production build 通过。Vite 有既有 chunk 分包提示和 Browserslist 数据偏旧提示，不影响构建成功，但需后续常规处理。
- 镜像 ID：`sha256:965af798f479e4e429509e19418493ad63a5aaab89fc3853b601760f4287f57b`；revision label 明确包含 `-dirty-20261203`。
- Nginx 基础镜像固定为 `nginx:1.30.8-alpine@sha256:8eb04fe3b385090e9aa02961f77398ad09b6bf33ab07f6669a5bb7acce22c0d3`，构建时执行 `apk upgrade --no-cache`。候选运行层识别为 Alpine 3.24.4。

## 新鲜漏洞扫描

- 使用 2026-12-02 19:16 UTC 更新的 Trivy vulnerability DB，对上述候选 Image ID 扫描。
- 结果：0 Critical / 0 High / 0 Medium / 0 Low / 0 Unknown；完整 JSON：`2026-12-03-trivy-web-security-candidate.json`。
- 运行层仍包含 `brotli-libs 1.2.1-r0`（经镜像本地 APK 数据库只读核实），但 Nginx `-V` 未显示 Brotli 动态模块/编译参数；与生产旧镜像中触发 `CVE-2026-111497` 的旧版本 `1.1.0-r2` 不同，候选扫描未再发现漏洞。

## 隔离运行冒烟

- 创建临时自签名证书、临时 Docker 卷和 `--internal` 专用网络，只运行候选 Web 与只读探针容器；探针/容器/网络/临时卷均在 finally 清理。
- 容器健康检查通过；Nginx `-t` 配置测试通过。
- 对候选容器进行只读请求：HTTP `/health` 为 200；HTTPS `/` 为 200；HTTPS `/assets/main.js` 对 gzip 请求返回 `Content-Encoding: gzip`。
- 没有接入生产网络、生产卷、数据库、正式 R2 或其他服务；未修改生产运行状态。

## 限制与结论

- 该结果只证明 dirty 候选的构建、镜像漏洞扫描、Nginx 配置、健康检查、HTTPS 静态页面和 gzip 冒烟通过；未完成完整浏览器/Playwright 管理员回归、API 反代联调、真实 TLS 证书链测试、CDN/Cloudflare 路径或干净提交的可复现构建。
- 本地候选没有替换或停止生产 Web 镜像 `sakurafilter-web:1.0.58-523eeb6`（Image ID `sha256:199532120bb388c391b32f79981e563250481daee4cfb98dbbc0468a0c6528a4`）。生产旧镜像仍有 Critical/High finding，不能把候选结果套用到当前生产镜像。
- 生产整体仍为 **NO-GO**；下一步应在干净、带源码 revision 的候选构建中重现并复测此修复，完成完整浏览器及 API 反代验证，然后继续处置其他服务镜像风险。

## 工具

- CodeGraph 上下文；无关结果后按项目规则精确读取 Dockerfile / Nginx 配置及工作区差异。
- PowerShell、Docker CLI、Trivy 0.76.2、容器内 `apk`/`nginx`/`curl`、Git。临时容器只连隔离内部网络，探针完成后清理。
