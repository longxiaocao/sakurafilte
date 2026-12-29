// 运行时配置默认值；生产环境由 docker/entrypoint-web.sh 按 BATCH_RENDER_LIMIT 环境变量重写。
window.__SAKURA_CONFIG__ = { batchRenderLimit: 1000 }
