// E2E 共享鉴权工具: 真实 JWT 登录 + 注入 localStorage
//   WHY (2026-09-13 QA 定位): 多数 spec 注入旧 dev token (perf-import-token-not-for-production-use),
//     该值走 X-Admin-Token, 需与后端 Auth__DevStaticToken 严格一致; 部署配置不一致时
//     所有后台 API 401 → 页面跳登录页, 且宽松断言 (h1/.el-input 登录页也有) 造成"假通过"。
//     统一改用真实 JWT 登录 (admin-users.spec.ts 已验证模式), 与后端配置解耦, 稳定可靠。
//   登录限流: 由 docker-compose.yml RateLimit__AuthPermitsPerMinute=999 (dev 部署) 兜底,
//     但各 spec 仍应在 beforeAll 缓存复用一次登录, 避免无效重复调用。
import fs from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { type APIRequestContext, type Page } from '@playwright/test'

export interface AdminAuth {
  token: string
  refreshToken: string
  user: { id?: number; username: string; role: string } | null
  expiresAt: number
}

const BACKEND = process.env.BACKEND_URL || 'http://localhost:5148'
const ADMIN_USER = 'admin'

function isLoopbackBackend(url: string): boolean {
  try {
    const host = new URL(url).hostname.replace(/^\[|\]$/g, '')
    return host === 'localhost' || host === '127.0.0.1' || host === '::1'
  } catch {
    return false
  }
}

// WHY: 本机与 CI 不一定显式导出 ADMIN_PWD；按 env → 仓库 .env/.env.prod → 内置兜底的顺序解析，
//   让所有依赖真实登录的 E2E 零配置可运行，同时口令仍只存在环境文件、不进入源码与日志。
//   安全边界：仅当后端是本机回环地址时才读取仓库环境文件；指向远端环境时必须显式提供 ADMIN_PWD，
//   防止测试误用本地保存的生产口令操作远端系统。
export function resolveAdminPassword(): { password: string; source: string } {
  if (process.env.ADMIN_PWD) return { password: process.env.ADMIN_PWD, source: 'ADMIN_PWD' }
  if (process.env.INITIAL_ADMIN_PASSWORD) {
    return { password: process.env.INITIAL_ADMIN_PASSWORD, source: 'INITIAL_ADMIN_PASSWORD' }
  }
  if (!isLoopbackBackend(BACKEND)) {
    return { password: 'Admin@2026', source: '内置兜底默认值(远端后端请显式设置 ADMIN_PWD)' }
  }
  const repoRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../../../')
  // 本地开发环境文件优先于生产环境文件；口令值不回显到任何输出。
  for (const name of ['.env', '.env.prod']) {
    const file = path.join(repoRoot, name)
    if (!fs.existsSync(file)) continue
    const text = fs.readFileSync(file, 'utf8').replace(/^\uFEFF/, '')
    const lines = [...text.matchAll(/^\s*INITIAL_ADMIN_PASSWORD\s*=\s*(.*)$/gm)]
    const value = lines.at(-1)?.[1]?.trim().replace(/^(["'])(.*)\1$/, '$2')
    if (value) return { password: value, source: name }
  }
  return { password: 'Admin@2026', source: '内置兜底默认值' }
}

const resolvedPwd = resolveAdminPassword()
export const ADMIN_PWD = resolvedPwd.password
const ADMIN_PWD_SOURCE = resolvedPwd.source

// 通过 API 登录获取 JWT (beforeAll 调用一次, 结果缓存复用)
export async function loginAsAdmin(request: APIRequestContext): Promise<AdminAuth> {
  const resp = await request.post(`${BACKEND}/api/auth/login`, {
    data: { username: ADMIN_USER, password: ADMIN_PWD },
    headers: { 'Content-Type': 'application/json' },
    timeout: 15000
  })
  if (!resp.ok()) {
    const body = await resp.text().catch(() => '')
    // 🔧 fix(2026-12-09): 401 时补一句可操作的提示。
    //   WHY: 本 helper 的兜底默认密码只对某一套环境成立; 换 checkout/换库后 admin 密码不同,
    //   表现为所有 spec 集体 401 — 看起来像"用例全挂", 实际是凭据不对, 浪费排查时间。
    //   这里不猜密码 (硬编码多个候选值有泄露风险), 只把当前生效值与覆盖方式点出来。
    const hint =
      resp.status() === 401
        ? `\n  ↳ 当前使用密码来源: ${ADMIN_PWD_SOURCE}`
          + `\n  ↳ 若确知本环境密码, 用 ADMIN_PWD=<password> 覆盖后重跑, 例如:`
          + `\n      ADMIN_PWD='***' npx playwright test <spec>`
          + `\n  ↳ 直接验证: curl -s -X POST ${BACKEND}/api/auth/login -H 'Content-Type: application/json'`
          + ` -d '{"username":"${ADMIN_USER}","password":"***"}'`
        : ''
    throw new Error(`JWT 登录失败: ${resp.status()} ${body}${hint}`)
  }
  const d = await resp.json()
  return {
    token: d.accessToken,
    refreshToken: d.refreshToken,
    user: d.user ?? { username: ADMIN_USER, role: 'admin' },
    expiresAt: Date.now() + (d.expiresIn ?? 3600) * 1000
  }
}

// 注入完整鉴权状态到 localStorage (useAdminAuth 新 key, 强制 zh-CN locale)
export async function injectAdminAuth(page: Page, auth: AdminAuth): Promise<void> {
  await page.addInitScript((a) => {
    localStorage.setItem('sakura_locale', 'zh-CN')
    localStorage.setItem('sakura_admin_auth', JSON.stringify(a))
  }, auth)
}
