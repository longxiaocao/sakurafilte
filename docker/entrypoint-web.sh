#!/bin/sh
# 生产 web 容器启动入口：把 BATCH_RENDER_LIMIT 环境变量写入运行时配置 /config.js，
# 之后交给官方 nginx entrypoint 启动（无需重新构建镜像即可调整批量渲染上限）。
set -eu

LIMIT="${BATCH_RENDER_LIMIT:-1000}"
case "$LIMIT" in
  ''|*[!0-9]*) LIMIT=1000 ;;
esac

cat > /usr/share/nginx/html/config.js <<CONFIG
window.__SAKURA_CONFIG__ = { batchRenderLimit: ${LIMIT} };
CONFIG

exec /docker-entrypoint.sh nginx -g 'daemon off;'
