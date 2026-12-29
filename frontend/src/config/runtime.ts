// 运行时前端配置：生产容器启动时由 docker/entrypoint-web.sh 生成 /config.js 注入
//   window.__SAKURA_CONFIG__，改配置只需重建 web 容器（无需重新构建镜像）。
//   开发环境回退到 public/config.js 与 VITE_* 构建变量。
export const DEFAULT_BATCH_RENDER_LIMIT = 1000

interface SakuraRuntimeConfig {
  batchRenderLimit?: number | string
}

declare global {
  interface Window {
    __SAKURA_CONFIG__?: SakuraRuntimeConfig
  }
}

/** 批量逐行结果最多渲染的行数（仅限制 DOM，不丢数据/不移除状态） */
export function resolveBatchRenderLimit(): number {
  const runtime = typeof window !== 'undefined' ? window.__SAKURA_CONFIG__?.batchRenderLimit : undefined
  const raw = runtime ?? import.meta.env.VITE_BATCH_RENDER_LIMIT
  const n = Number(raw)
  if (Number.isFinite(n) && n >= 1) return Math.floor(n)
  return DEFAULT_BATCH_RENDER_LIMIT
}
