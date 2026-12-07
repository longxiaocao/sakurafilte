// 部署后 chunk 哈希失配自动恢复
//   WHY: SPA 发布新版本后, 仍持有旧 bundle 的标签页在路由懒加载时会请求已被替换的旧 chunk
//     (形如 /assets/AggregateSearchView-OLD.js 返回 404), 导致所有导航菜单点击失效。
//     控制台表现为 "Failed to fetch dynamically imported module"。
//     捕获该失败后自动 reload 一次, 拉取新 index.html + bundle, 用户无感恢复, 无需手动清缓存。
//   防护: 用 sessionStorage 时间戳限流, 冷却窗口内最多自动刷新一次, 避免死循环。
//   REF https://vite.dev/guide/troubleshooting#error-code-failed-to-fetch-dynamically-imported-module

const RECOVERY_KEY = 'sakurafilter:chunk-recovery:v1'
const COOLDOWN_MS = 30_000

/** 判断是否为动态 import / chunk 加载失败 (覆盖 Chrome/Firefox/Safari 表述差异) */
function isChunkLoadFailure(reason: unknown): boolean {
  const msg = reason instanceof Error ? reason.message : String(reason ?? '')
  return /dynamically imported module|loading chunk \d+ failed|chunkloaderror|failed to fetch.*\.js/i.test(msg)
}

/** 安装 chunk 加载失败自动恢复。应在路由挂载前调用, 以便捕获初始导航的懒加载失败。
 *  返回卸载函数, 便于测试隔离与热更新场景清理。 */
export function installChunkRecovery(): () => void {
  const onRejection = (event: PromiseRejectionEvent) => {
    if (!isChunkLoadFailure(event.reason)) return

    const now = Date.now()
    const last = Number(sessionStorage.getItem(RECOVERY_KEY) ?? 0)
    if (now - last < COOLDOWN_MS) {
      // 冷却窗口内已自动刷新过仍失败 -> 清除标记并停止, 避免无限刷新恶化体验
      sessionStorage.removeItem(RECOVERY_KEY)
      return
    }

    sessionStorage.setItem(RECOVERY_KEY, String(now))
    // index.html 配置 no-cache, reload 会向服务端协商取最新入口, 从而加载新 bundle
    window.location.reload()
  }

  // 新版本稳定运行超过冷却窗口后清除标记, 保证后续每次部署仍能自动恢复
  const onLoad = () => {
    const last = Number(sessionStorage.getItem(RECOVERY_KEY) ?? 0)
    if (last > 0 && Date.now() - last > COOLDOWN_MS) {
      sessionStorage.removeItem(RECOVERY_KEY)
    }
  }

  window.addEventListener('unhandledrejection', onRejection)
  window.addEventListener('load', onLoad)

  return () => {
    window.removeEventListener('unhandledrejection', onRejection)
    window.removeEventListener('load', onLoad)
  }
}
