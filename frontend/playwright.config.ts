// Day 11 P4.3 + P0-E2E-2: Playwright 配置
//   testDir: './tests' 包含两个子目录
//     - visual/: 视觉回归 (依赖数据, 本地跑)
//     - functional/: 功能性 smoke (CI 空库友好, 只验证页面加载)
//   WHY 拆分: CI 空库跑视觉回归会因 baseline 不匹配失败, 功能性 smoke 不依赖数据
import { defineConfig, devices } from '@playwright/test'

export default defineConfig({
  testDir: './tests',
  // P0-E2E 修复: 只匹配 .spec.ts, 排除 vitest 的 .test.ts (避免 Playwright 误扫 contract 目录)
  testMatch: '**/*.spec.ts',
  // 全并行: 各 spec 文件有独立 beforeAll/afterAll, 无跨文件共享状态; describe.serial 保护文件内串行
  //   WHY workers=2: 平衡速度和 AuthPermitsPerMinute=5 限流; 4 workers 同时登录会 429
  //   🔧 fix(2026-09-13): 跨浏览器时降为 workers=1 — webkit 渲染慢, 3 浏览器 × 2 workers 并发时
  //     负载过高导致 SPA 页面加载 >30s 超时 (12 个 webkit 失败全为 goto 超时), 降并发从根因缓解
  fullyParallel: true,
  workers: process.env.ENABLE_CROSS_BROWSER === '1' ? 1 : 2,
  // 🔧 fix(2026-09-13): 全局 test timeout 30s → 60s — webkit 高负载下页面加载可达 30-45s,
  //   30s test timeout 会先于导航超时触发导致误报 (12 个 webkit 失败), 60s 容纳导航+断言
  timeout: 60000,
  reporter: [['list'], ['html', { open: 'never', outputFolder: 'playwright-report' }]],
  use: {
    baseURL: process.env.BASE_URL || 'http://localhost:5175',
    headless: true,
    viewport: { width: 1440, height: 900 },
    // 🔧 fix(2026-12-09): 固定浏览器语言为 zh-CN。
    //   WHY: i18n 的 detectLocale() 在 localStorage 无 sakura_locale 时跟随 navigator.language;
    //   Playwright 默认发 en-US, 于是应用默认渲染英文, 而 tests/e2e/ 下大量用例按中文文案定位
    //   (如 getByPlaceholder('输入关键词 (产品名 / OEM / 机型 / 品牌)')), 会全部"element(s) not found"。
    //   这些用例不在 e2e.yml 的空库作业里跑 (那里只跑 smoke.spec.ts), 所以长期没人发现;
    //   现由 frontend-audit-regression.yml 在自托管 perf 栈上兜底。
    //   需要英文的用例自己在 localStorage 写 sakura_locale='en-US' (显式优先于本默认值)。
    locale: 'zh-CN',
    actionTimeout: 10000,
    navigationTimeout: 15000,
    // 本地可用 BASE_URL=https://localhost (自签证书) 跑 E2E; CI 用 http dev server 不受影响
    ignoreHTTPSErrors: true,
    // 🔧 fix(2026-08-22): 本机无 playwright chromium 时可用系统浏览器 (BROWSER_CHANNEL=msedge/chrome),
    //   未设置则走 playwright 自带 chromium (CI 默认), 行为不变
    channel: process.env.BROWSER_CHANNEL as any || undefined
  },
  projects: [
    {
      name: 'chromium',
      use: { ...devices['Desktop Chrome'] }
    },
    // 🔧 add(2026-09-13 生产测试): 跨浏览器兼容性 — ENABLE_CROSS_BROWSER=1 时启用 firefox/webkit
    //   默认关闭: firefox/webkit 渲染差异可能引入 flaky, 仅生产部署测试/发布前手动开启
    ...(process.env.ENABLE_CROSS_BROWSER === '1'
      ? [
          { name: 'firefox', use: { ...devices['Desktop Firefox'] } },
          { name: 'webkit', use: { ...devices['Desktop Safari'] } }
        ]
      : [])
  ]
})
