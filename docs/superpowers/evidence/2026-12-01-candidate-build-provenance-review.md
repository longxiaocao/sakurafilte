# 候选镜像构建可追溯性复核（只读，2026-12-01）

## 发现

1. 隔离候选 API `sakurafilter-api:candidate-go-20261130-r5` 的 image ID 为 `sha256:3958585ba7dd43ba26c7c951b723f9d416681192c0f3a819b5a2ce22edd15e78`；Web `sakurafilter-web:candidate-go-20261130-r4` 为 `sha256:596433a70ed54742c4b75b109312c7876d7b4a5bf23ed1830e05e355de10f21e`。二者均标记 revision `1cac14f52a3baa598345ea8df7562332c37742e6` 和 `source-tree-state=dirty`，但 API 与 Web 的 `source-tree-sha256` 分别为 `99309d1425b5a5c68eb406e5229b28a8c00287b2e3bce33243eeb21656477922` 与 `6f2931ad05d82777eb8039c08bc28546f23500f76fcfc85ef8c03147beefca52`。
2. 仓库搜索未找到生成这两个 `source-tree-sha256` 的脚本/命令或将哈希绑定到 Docker build context 的流程。它们目前只能说明候选携带了这些字符串，不能复现或证明各镜像究竟包含哪些 dirty 文件。
3. 生产 Compose 的构建输入是 API `context: ./backend` + `../docker/Dockerfile.api`，Web `context: .` + `docker/Dockerfile.web`；`scripts/deploy-prod.sh` 仍会执行 `docker compose build api` 和 `docker compose up ... --build web`。
4. GitHub Actions `.github/workflows/docker.yml` 则分别构建 `./backend/Dockerfile` 与 `./frontend/Dockerfile`，镜像按 backend/frontend 命名空间发布。它与生产 Compose 使用的 Dockerfile 不一致，因此该 workflow 的成功不能证明生产镜像构建输入已通过相同验证，也没有把当前本地 r5/r4 digest 作为生产发布产物。
5. 当前生产 API 的运行 image label 没有 `org.opencontainers.image.revision`。构建文件和部署路径没有显示候选标签、生产不可变 tag 与已验证 digest 之间存在强制绑定。

## 影响与判定

- 阶段 1 的“候选 revision、digest、构建输入唯一可追溯”仍未满足；r5/r4 不能冻结为上线候选。
- 不应以 GitHub Actions 绿色或本机候选扫描结果替代生产 Compose 构建链路验证；也不应在 dirty master 上直接触发生产 `build/up`。
- 本轮仅读取镜像元数据、Dockerfile、Compose、部署脚本与 CI workflow；未构建镜像、未推送镜像、未执行部署脚本，也未修改生产资源。

## 下一步收敛方案

先明确一个权威生产构建定义，让 CI、候选构建和部署共用同一 Dockerfile/context 与固定 build args；要求 clean commit、OCI revision 和可重放的 build-context digest；候选按不可变 tag/digest 构建并扫描，部署只引用已验收 digest，不在生产步骤中隐式重建同 tag。补充静态契约测试，断言生产 Compose、CI 与构建入口一致，再用隔离候选验证构建和部署引用关系。该修复应在隔离分支完成，不覆盖当前 master 上的既有 dirty 改动。
