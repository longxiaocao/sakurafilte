// ADR #71: legacy JSONL ETL 正式退役后的浏览器与 API 回归
//
// 覆盖:
//   1. 旧 /api/etl/* 与 /api/admin/etl/{upload,trigger,template,progress,history,task,pause,resume} 全部 404
//   2. 新运维端点契约: GET /api/admin/etl/reindex/status (无 token 401 / 有 token 200)、
//      POST /api/admin/etl/reindex-all (无 token 401)
//   3. /admin/etl 页面只保留「正式 OEM 目录导入 + 下线说明 + Meili 重建 + 告警状态」，
//      旧控件不再渲染；确认取消不发请求；确认后调用重建并展示成功提示
//
// 写入型专项测试：必须通过 requireIsolatedMutationEnv 隔离闸门（参见 README-isolated.md）

import { test, expect, type Page } from '@playwright/test'
import { loginAsAdmin, injectAdminAuth, type AdminAuth } from './helpers/auth'
import { requireIsolatedMutationEnv } from './helpers/isolated-env'

const BASE = process.env.BASE_URL || 'http://localhost:5175'
const BACKEND = process.env.BACKEND_URL || 'http://localhost:5148'
const SHOT_DIR = 'test-results'

let adminAuth: AdminAuth | null = null

test.beforeAll(async ({ request }) => {
  requireIsolatedMutationEnv('real-etl-flow')
  adminAuth = await loginAsAdmin(request)
})

function authHeaders(): Record<string, string> {
  if (!adminAuth) throw new Error('beforeAll 未执行')
  return { Authorization: `Bearer ${adminAuth.token}` }
}

async function injectAdminContext(page: Page): Promise<void> {
  if (!adminAuth) throw new Error('beforeAll 未执行')
  await injectAdminAuth(page, adminAuth)
}

test.describe('ADR #71 legacy ETL 退役回归', () => {
  test('1. 旧 legacy ETL 端点全部返回 404', async ({ request }) => {
    const headers = authHeaders()
    const legacy: Array<{ method: 'get' | 'post' | 'delete'; path: string; data?: unknown }> = [
      { method: 'get', path: '/api/etl/status' },
      { method: 'post', path: '/api/etl/import', data: { jsonlPath: '/tmp/nonexistent.jsonl', mode: 'upsert', entityType: 'products' } },
      { method: 'post', path: '/api/etl/import-xrefs', data: { jsonlPath: '/tmp/nonexistent.jsonl', mode: 'insert-only' } },
      { method: 'post', path: '/api/admin/etl/trigger', data: { jsonlPath: '/tmp/nonexistent.jsonl', mode: 'upsert' } },
      { method: 'post', path: '/api/admin/etl/upload?entity=xrefs' },
      { method: 'get', path: '/api/admin/etl/template' },
      { method: 'get', path: '/api/admin/etl/progress' },
      { method: 'get', path: '/api/admin/etl/progress/stream' },
      { method: 'get', path: '/api/admin/etl/history?limit=10' },
      { method: 'get', path: '/api/admin/etl/history/aggregate' },
      { method: 'delete', path: '/api/admin/etl/task', data: { reason: 'e2e', reasonCode: 'OTHER' } },
      { method: 'post', path: '/api/admin/etl/pause' },
      { method: 'post', path: '/api/admin/etl/resume' }
    ]
    for (const item of legacy) {
      let status = 0
      if (item.method === 'get') {
        status = (await request.get(`${BACKEND}${item.path}`, { headers, timeout: 10000 })).status()
      } else if (item.method === 'post') {
        status = (await request.post(`${BACKEND}${item.path}`, { headers, data: item.data, timeout: 10000 })).status()
      } else {
        status = (await request.delete(`${BACKEND}${item.path}`, { headers, data: item.data, timeout: 10000 })).status()
      }
      expect(status, `${item.method.toUpperCase()} ${item.path} 应已下线返回 404`).toBe(404)
    }
  })

  test('2. 新重建端点鉴权与状态快照契约', async ({ request }) => {
    const headers = authHeaders()
    // 无 token → 401（DevTokenAuthMiddleware 保护 /api/admin 前缀）
    const noAuthGet = await request.get(`${BACKEND}/api/admin/etl/reindex/status`, { timeout: 10000 })
    expect(noAuthGet.status()).toBe(401)
    const noAuthPost = await request.post(`${BACKEND}/api/admin/etl/reindex-all`, { timeout: 10000 })
    expect(noAuthPost.status()).toBe(401)

    // 有 JWT → 200 状态快照
    const resp = await request.get(`${BACKEND}/api/admin/etl/reindex/status`, { headers, timeout: 10000 })
    expect(resp.status()).toBe(200)
    const body = await resp.json()
    expect(typeof body.inProgress).toBe('boolean')
    expect(typeof body.status).toBe('string')
    expect(typeof body.indexed).toBe('number')
    expect(typeof body.rowsTotal).toBe('number')
    // 隔离环境此时不应有重建任务在跑（防止遗留后台任务污染后续用例）
    expect(body.inProgress).toBe(false)
  })

  test('3. /admin/etl 页面只保留正式导入/下线说明/重建卡片，旧控件不再渲染', async ({ page }) => {
    await injectAdminContext(page)

    let reindexCalls = 0
    await page.route('**/api/admin/etl/reindex-all', async (route) => {
      reindexCalls += 1
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({ message: 'Meilisearch 全量重建已触发 (后台执行)' })
      })
    })

    await page.goto(`${BASE}/admin/etl`, { waitUntil: 'domcontentloaded', timeout: 30000 })
    await expect(page.getByTestId('admin-etl-view')).toBeVisible({ timeout: 15000 })
    await expect(page.getByTestId('etl-legacy-retired-notice')).toBeVisible()
    await expect(page.getByTestId('etl-reindex-btn')).toBeVisible()
    await expect(page.getByTestId('etl-reindex-status-tag')).toBeVisible()

    // 旧控件/旧按钮不再渲染
    for (const gone of ['etl-trigger-btn', 'etl-pause-btn', 'etl-cancel-btn', 'etl-resume-btn', 'etl-upload-btn']) {
      await expect(page.getByTestId(gone)).toHaveCount(0)
    }
    // 页面状态标签来自真实后端 /api/admin/etl/reindex/status（隔离环境空闲）
    await expect(page.getByTestId('etl-reindex-status-tag')).toContainText(/空闲|Idle/, { timeout: 10000 })

    // 点击重建 → 二次确认取消 → 不发送 POST
    await page.getByTestId('etl-reindex-btn').click()
    await expect(page.locator('.el-message-box').first()).toBeVisible({ timeout: 5000 })
    await page.locator('.el-message-box__btns .el-button:not(.el-button--primary)').first().click()
    await expect(page.locator('.el-message-box').first()).toBeHidden({ timeout: 5000 })
    expect(reindexCalls).toBe(0)

    // 再次点击 → 确认 → 发送 POST 并显示成功提示
    await page.getByTestId('etl-reindex-btn').click()
    await expect(page.locator('.el-message-box').first()).toBeVisible({ timeout: 5000 })
    await page.locator('.el-message-box__btns .el-button--primary').first().click()
    await expect.poll(() => reindexCalls, { timeout: 5000 }).toBe(1)
    await expect(page.getByTestId('etl-reindex-triggered-msg')).toBeVisible({ timeout: 8000 })
    const successToast = page
      .locator('.el-message__content')
      .filter({ hasText: /全量重建已触发|重建/ })
      .first()
    await expect(successToast).toBeVisible({ timeout: 8000 })

    // 等待确认弹窗关闭动画结束再截图，避免遮罩残留在交付证据中
    await expect(page.locator('.el-message-box').first()).toBeHidden({ timeout: 5000 })
    await page.waitForTimeout(300)
    await page.screenshot({ path: `${SHOT_DIR}/real-etl-flow-retired.png`, fullPage: true })
  })
})
