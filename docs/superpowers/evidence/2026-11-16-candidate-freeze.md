# 候选冻结证据（2026-11-16）

## 候选镜像

| 服务 | Tag | 本地镜像 digest | OCI revision | 构建时间 |
| --- | --- | --- | --- | --- |
| API | `sakurafilter-api:candidate-59436475a081-20261114` | `sha256:b57e59bba9bb34375aa0b020a0966ed19068301edcd6c8aa809eb7311c614a77` | `59436475a081` | `2026-11-13T23:52:18Z` |
| Web | `sakurafilter-web:candidate-59436475a081-20261114` | `sha256:01bf8794da26d1bd0631bcb986f4fd17c00f3ccc74194497e2c4d2437f08d590` | `59436475a081` | `2026-11-14T00:12:12Z` |

## 构建基础镜像（本机已缓存 digest）

| 用途 | 镜像 | 本地 digest |
| --- | --- | --- |
| API runtime | `mcr.microsoft.com/dotnet/aspnet:8.0-alpine` | `sha256:862a092806bace0c5219879fdbc42da770ac4975a35499ecadc9ede79a21d244` |
| API build | `mcr.microsoft.com/dotnet/sdk:8.0` | `sha256:306301580fcaa5b445180e759db59309979002d1000669cb4cf58a567d0014bc` |
| Web runtime | `nginx:1.29-alpine` | `sha256:5616878291a2eed594aee8db4dade5878cf7edcb475e59193904b198d9b830de` |
| Web build | `node:20-alpine` | `sha256:fb4cd12c85ee03686f6af5362a0b0d56d50c58a04632e6c0fb8363f609372293` |

当前 Git HEAD 为 `59436475a081636b8fb58b9a4bc3853547526f9d`。镜像标签、digest 与 OCI revision 已和 HEAD 短修订核对。Web 镜像标记的 source state 为 `committed`；工作区既有文档修改、备份文件和本计划未被纳入镜像，也未做清理。

## 扫描记录

- Trivy `0.76.2`；本轮通过 `ghcr.io/aquasecurity/trivy-db:2` 成功更新独立扫描缓存，漏洞库版本 `2`，数据库更新时间 `2026-11-15T12:50:30Z`，下载时间 `2026-11-15T18:12:11Z`（UTC）。数据库 `NextUpdate` 为 `2026-11-16T12:50:30Z`，执行扫描时尚未到期。
- 默认 `mirror.gcr.io` 源连接超时；显式改用 GHCR 后完整数据库下载成功。使用新缓存重新扫描 API 与 Web 镜像，均为 Critical `0`、High `0`。完整 JSON：
  - `docs/superpowers/evidence/2026-11-16-api-candidate-trivy.json`
  - `docs/superpowers/evidence/2026-11-16-web-candidate-trivy.json`
- 尝试用独立缓存刷新漏洞库失败：`mirror.gcr.io` 连接超时。虽然 GHCR registry 探测可达，但不能据此推断 Trivy DB 源已恢复；本次报告使用的漏洞库已过其 `NextUpdate`，不得标记为当前数据库扫描。
- `npm --prefix frontend audit --omit=dev --json` 对仓库锁文件报告 7 High、4 Moderate、0 Critical，总计 11 项；7 个 High 均标记存在修复版本。完整报告：`docs/superpowers/evidence/2026-11-16-frontend-npm-audit.json`。该报告反映候选 revision 对应的受跟踪锁文件，不等价于 Web 容器运行时漏洞扫描；其可达性、构建依赖/运行依赖边界及修复影响需在阶段 5 评估。

## 阶段结论

候选镜像身份、build/runtime 基础镜像 digest 和本轮扫描材料均已冻结。前端依赖审计发现的 High 项待阶段 5 做可达性/运行时边界与修复评估，不影响阶段 1 扫描材料完整性。阶段 1 完成；本次未修改镜像、容器、生产配置、数据库、对象存储或依赖版本。
