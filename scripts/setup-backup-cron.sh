#!/usr/bin/env bash
# 部署/重建 SakuraFilter 备份调度容器 (常驻 crond, 不依赖 Windows 登录态)
#
# 用法: bash scripts/setup-backup-cron.sh
# 验证: docker exec sakura-backup-cron crontab -l
#       docker logs sakura-backup-cron
#
# 安全说明: 容器挂载 docker.sock (等价宿主机 root)。仅运行仓库内受控脚本,
#   不映射任何端口, 不授予额外 capability。若环境不允许挂载 docker.sock,
#   可保留 Windows 计划任务作为唯一调度源 (用户注销期间不执行)。
set -euo pipefail

cd "$(dirname "$0")/.."

IMAGE="sakurafilter-backup-cron:1.0"
CONTAINER="sakura-backup-cron"

echo "==> 构建备份调度镜像 $IMAGE ..."
docker build -t "$IMAGE" scripts/backup-cron

if docker ps -a --format '{{.Names}}' | grep -qx "$CONTAINER"; then
    echo "==> 移除旧容器 $CONTAINER ..."
    docker rm -f "$CONTAINER" >/dev/null
fi

# Git Bash 会把 /var/run/... 改写成 C:/Program Files/Git/var/run/...,
# 用 MSYS_NO_PATHCONV 让参数原样传给 docker; 仓库路径用 pwd -W 取 Windows 原生路径。
HOST_PATH="$(pwd -W 2>/dev/null || pwd)"
echo "==> 挂载仓库目录: $HOST_PATH -> /workspace"

MSYS_NO_PATHCONV=1 docker run -d \
    --name "$CONTAINER" \
    --restart unless-stopped \
    -e TZ=Asia/Shanghai \
    -v /var/run/docker.sock:/var/run/docker.sock \
    -v "$HOST_PATH:/workspace" \
    "$IMAGE"

echo "✅ 备份调度容器已启动"
docker ps --filter "name=$CONTAINER" --format '{{.Names}}\t{{.Status}}'
echo "   调度规则: 每日 03:20 (Asia/Shanghai), 与 Windows 任务 03:00 错开 + 当日锁去重"
