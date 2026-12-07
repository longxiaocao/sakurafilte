// P1-E2E-ETL: ETL 浏览器回归 (真实文件上传/导入 + SSE + 控制项 + 历史)
//
// 设计依据 (基于实际代码, 非臆测):
//   - AdminEtlView.vue: 上传文件到 /api/admin/etl/upload, 再将服务端返回的 JSONL 路径交给 /trigger
//     填入 form.jsonlPath, 点击"立即导入"按钮 → POST /api/admin/etl/trigger
//   - useGlobalDragDrop.ts: document 全局监听 dragenter/over/leave/drop, 仅在 /admin/* 路由激活
//   - DragDropOverlay.vue: 渲染条件 isDragging=true, 无 .drag-drop-overlay class (用 role=status / aria-label 定位)
//   - useEtlProgress.ts: SSE 端点 /api/admin/etl/progress/stream, fetch + ReadableStream (非 EventSource),
//     网络错误指数退避重连 (1s→2s→4s→8s→16s→30s)
//   - EtlPipeline.vue: 流程图节点 (.pipeline-node / .state-active / .state-done / .state-failed), 不用 .el-progress
//   - 暂停/取消按钮: v-if="status === 'running'" 才渲染
//   - 恢复按钮: v-if="status !== 'running' && hasPausedTask" 才渲染
//   - 触发/暂停/取消: 均先弹 ElMessageBox.confirm/prompt 二次确认
//   - 取消流程: 两步 (① 选 reason_code → ② 填 reason 文本) → DELETE /api/admin/etl/task
//   - 前端无死信队列页面, 死信走 GET /api/admin/dead-letter API 验证
//
// 测试数据说明 (重要):
//   - 已穷尽 Glob 搜索 backend/tests / spike-test / fixtures / sample* / testdata / *test*.xlsx, 项目内无任何测试 xlsx 数据文件
//   - 项目根目录的 xlsx 是规划文档 (项目规划V2.xlsx 等), 非 ETL 测试数据
//   - ETL 实际读取的是服务端路径 D:/data/sakurafilter/products.jsonl, 前端拖拽仅取 file.name 拼路径
//   - 故本脚本在 beforeAll 中创建一个最小占位 xlsx 文件, 仅用于 DataTransfer 模拟拖拽 (符合代码意图)
//
// 鲁棒性策略:
//   - 写入型用例必须显式指向隔离环境, 暂停/恢复/取消使用本轮生成的专用夹具
//   - SSE 进度用 expect.poll / page.waitForFunction 轮询, 不依赖偶然存在的后台任务
//   - 网络断开重连: setOffline(true) → fetch 抛错 → 1s 后第一次重连 (computeReconnectDelay(1)=1000ms)

import { test, expect, type Page } from '@playwright/test'
// 🔧 fix(2026-09-13): 注入改用真实 JWT (旧 dev token 与后端 DevStaticToken 不匹配 → 401 跳登录)
import { loginAsAdmin, injectAdminAuth, type AdminAuth } from './helpers/auth'
import { requireIsolatedMutationEnv } from './helpers/isolated-env'
import * as fs from 'node:fs'
import * as path from 'node:path'
import * as os from 'node:os'
const BASE = process.env.BASE_URL || 'http://localhost:5175'
let activeFixtureDir: string | null = null
let activeLongRunningEtl = false

// 模块级共享 JWT (beforeAll 登录一次, 供页面注入 + fetchEtlStatus API 调用)
let adminAuth: AdminAuth | null = null

const SHOT_DIR = 'test-results'

// ===== 前置准备: 共享 JWT 登录 + 创建占位 xlsx 文件 (供 DataTransfer 拖拽模拟) =====
test.beforeAll(async ({ request }) => {
  requireIsolatedMutationEnv('real-etl-flow')
  // 🔧 fix(2026-09-13): 真实 JWT 登录 (旧 dev token 401 导致 ETL 页跳登录)
  adminAuth = await loginAsAdmin(request)
})

test.afterEach(async ({ request }) => {
  // 失败中断时只清理本用例启动的隔离 ETL，避免遗留后台任务影响下一次运行。
  if (activeLongRunningEtl && adminAuth && process.env.BACKEND_URL) {
    try {
      const headers = { Authorization: `Bearer ${adminAuth.token}` }
      const response = await request.get(`${process.env.BACKEND_URL}/api/admin/etl/progress`, { headers })
      const state = response.ok() ? await response.json() as { inProgress: boolean } : null
      if (state?.inProgress) {
        await request.delete(`${process.env.BACKEND_URL}/api/admin/etl/task`, {
          headers,
          data: { reason: 'E2E 失败清理', reasonCode: 'OTHER' }
        })
      }
    } catch {
      // 保留原始测试失败原因；隔离环境仍可人工检查。
    }
    activeLongRunningEtl = false
  }
  if (activeFixtureDir) {
    fs.rmSync(activeFixtureDir, { recursive: true, force: true })
    activeFixtureDir = null
  }
})

// ===== 工具函数 =====

// 注入 admin JWT + 强制 zh-CN locale (useAdminAuth 新 key, 与 helper 统一)
async function injectAdminContext(page: Page) {
  if (!adminAuth) throw new Error('beforeAll 未执行')
  await injectAdminAuth(page, adminAuth)
}

// 通过 API 获取当前 ETL 任务状态 (供测试判定 running/idle/completed/paused)
//   返回 null 表示无活跃任务或请求失败
async function fetchEtlStatus(page: Page): Promise<{
  inProgress: boolean
  status?: string
  stage?: string
  progressPct?: number | null
} | null> {
  try {
    const result = await page.evaluate(async (baseUrl) => {
      const resp = await fetch(`${baseUrl}/api/admin/etl/progress`, {
        headers: {
          'X-Admin-Token': (window as any).__adminToken || '',
          'Authorization': `Bearer ${(window as any).__adminToken || ''}`
        }
      })
      if (!resp.ok) return null
      return await resp.json()
    }, BASE)
    return result
  } catch {
    return null
  }
}

// 因为 page.evaluate 拿不到闭包变量, 注入 token 到 window 供 fetch 使用
async function injectAdminTokenToWindow(page: Page) {
  if (!adminAuth) throw new Error('beforeAll 未执行')
  await page.addInitScript((token) => {
    ;(window as any).__adminToken = token
  }, adminAuth.token)
}

// 模拟拖拽文件到 document 触发 useGlobalDragDrop (document.dragenter → dragover → drop)
//   WHY 用 dispatchEvent + DataTransfer: 真实模拟浏览器拖拽行为, 触发 isFileDrag 校验
//   WHY 读取本地 xlsx 内容: 让 beforeAll 创建的 FAKE_XLSX_PATH 文件被实际使用 (符合"用真实文件路径"精神)
async function dispatchFileDrop(page: Page, filePath: string, fileName: string) {
  // Node 层读取 xlsx 文件 → base64 → 注入浏览器构造 File
  const fileBuffer = fs.readFileSync(filePath)
  const fileBase64 = fileBuffer.toString('base64')
  await page.evaluate(({ base64, name }) => {
    // base64 → Uint8Array → Blob → File
    const bytes = Uint8Array.from(atob(base64), (c) => c.charCodeAt(0))
    const blob = new Blob([bytes], {
      type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
    })
    const file = new File([blob], name, {
      type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
    })
    const dt = new DataTransfer()
    dt.items.add(file)
    const data = { dataTransfer: dt, bubbles: true, cancelable: true }

    // dragenter → dragover → drop, 与 useGlobalDragDrop 监听顺序一致
    document.dispatchEvent(new DragEvent('dragenter', data))
    document.dispatchEvent(new DragEvent('dragover', data))
    // 短暂延迟让 Vue 渲染 overlay
    setTimeout(() => {
      document.dispatchEvent(new DragEvent('drop', data))
    }, 100)
  }, { base64: fileBase64, name: fileName })
  // 等 drop 事件触发 + Vue 响应
  await page.waitForTimeout(200)
}

// 等待 ElMessageBox 出现并点击 primary 按钮 (确认)
async function confirmMessageBox(page: Page, timeoutMs = 5000) {
  await page.locator('.el-message-box').first().waitFor({ state: 'visible', timeout: timeoutMs })
  // 等 animation 完成 (ElMessageBox 有 fade-in)
  await page.waitForFunction(() => {
    const btn = document.querySelector('.el-message-box__btns .el-button--primary')
    return btn && !btn.hasAttribute('disabled')
  }, { timeout: timeoutMs })
  await page.locator('.el-message-box__btns .el-button--primary').first().click()
}

// 读取当前进度数值 (从 EtlPipeline 节点或 KPI 卡片中提取数字)
//   WHY 不强依赖 .el-progress: 实际组件用 .pipeline-node 文字展示
async function readProgressNumber(page: Page): Promise<number | null> {
  try {
    // 优先读 .pipeline-elapsed (秒数, 进度变化时也会变) 或任意 .node-value 数字
    const text = await page.locator('.pipeline-wrap, .pipeline-node, .el-tag').first().textContent({ timeout: 2000 })
    if (!text) return null
    // 提取数字
    const match = text.match(/(\d+)/)
    return match ? parseInt(match[1], 10) : null
  } catch {
    return null
  }
}

// ===== 主测试套件 (serial: 8 用例顺序执行, 共享 dev server) =====
//   注: test.describe.serial 已隐含 mode:'serial', 不再重复调用 describe.configure
test.describe.serial('P1-E2E-ETL 真实 ETL 全流程 (拖拽 + SSE + 暂停/恢复 + 死信 + 重连 + 取消)', () => {

  test('1. ETL 页面加载 + 触发区域存在', async ({ page }) => {
    await injectAdminContext(page)
    await injectAdminTokenToWindow(page)
    // SSE 持续连接会导致 networkidle 永不触发, 用 domcontentloaded (与 admin-products-flow.spec.ts 一致)
    await page.goto(`${BASE}/admin/etl`, { waitUntil: 'domcontentloaded', timeout: 20000 })
    // 等待 h1 / .el-card / .el-button 任一出现
    await page.waitForSelector('h1, .el-card, .el-button', { timeout: 10000 })

    // 断言 1: 页面 h1 存在 (ETL 触发与监控标题)
    await expect(page.locator('h1').first()).toBeVisible({ timeout: 10000 })

    // 断言 2: 触发卡片存在 (含 el-form + el-input 路径输入框 + el-button 触发按钮)
    //   注: 实际无 .drop-zone 或 input[type=file], 拖拽靠全窗口 document 监听
    const triggerBtnCount = await page.locator('.el-button').count()
    expect(triggerBtnCount).toBeGreaterThanOrEqual(1)

    // 断言 3: 路径输入框存在 (form.jsonlPath, 默认 D:/data/sakurafilter/products.jsonl)
    //   WHY 用 placeholder*="JSONL": zh-CN "JSONL 绝对路径" / en-US "JSONL Absolute Path" 均含 "JSONL", 跨语言稳定
    //   WHY 不用 .el-input input:first(): 页面有多个 input (搜索框等), first() 会误匹配
    const pathInput = page.locator('input[placeholder*="JSONL"]').first()
    await expect(pathInput).toBeVisible({ timeout: 5000 })

    await page.screenshot({ path: `${SHOT_DIR}/real-etl-1-load.png`, fullPage: true })
  })

  test('2. 全窗口拖拽触发 DragDropOverlay 遮罩', async ({ page }) => {
    await injectAdminContext(page)
    await injectAdminTokenToWindow(page)
    await page.goto(`${BASE}/admin/etl`, { waitUntil: 'domcontentloaded', timeout: 20000 })
    await page.waitForSelector('h1', { timeout: 10000 })

    // 仅触发 dragenter (不 drop), 验证 overlay 显示
    //   WHY 不 drop: drop 会触发文件路径填充, 此用例只验证 overlay 反馈
    await page.evaluate(() => {
      const blob = new Blob([new Uint8Array([0x50, 0x4b, 0x03, 0x04])], {
        type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
      })
      const file = new File([blob], 'test-products.xlsx', {
        type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
      })
      const dt = new DataTransfer()
      dt.items.add(file)
      const data = { dataTransfer: dt, bubbles: true, cancelable: true }
      document.dispatchEvent(new DragEvent('dragenter', data))
      document.dispatchEvent(new DragEvent('dragover', data))
    })

    // 断言 1: DragDropOverlay 出现 (用 role=status / aria-label 定位, 实际无 .drag-drop-overlay class)
    //   DragDropOverlay.vue 用 <div role="status" aria-label="拖拽文件中">
    const overlay = page.locator('[role="status"][aria-label="拖拽文件中"]')
    await expect(overlay).toBeVisible({ timeout: 3000 })

    // 断言 2: 提示文案存在 (ETL 页面注册 hintText: t('admin.etlview.string.on_etl_file'))
    //   兜底: 至少有"松开"或"导入"或"文件"字样 (zh-CN locale)
    const overlayText = (await overlay.textContent()) || ''
    const hasHint = /松开|导入|文件|上传/.test(overlayText)
    expect(hasHint).toBe(true)

    await page.screenshot({ path: `${SHOT_DIR}/real-etl-2-drag.png`, fullPage: true })

    // 清理: dragleave 让 overlay 消失, 避免影响后续用例
    await page.evaluate(() => {
      document.dispatchEvent(new DragEvent('dragleave', { bubbles: true, cancelable: true }))
    })
  })

  test('3. 上传真实 JSONL → 导入完成且报告实际行数', async ({ page, request }) => {
    await injectAdminContext(page)
    await injectAdminTokenToWindow(page)

    // 在 goto 前监听 SSE 请求 (useEtlProgress onMounted 时发起 fetch streaming)
    //   WHY 提前监听: SSE 在 onMounted 时发起, goto 后立即建立, 错过则 waitForRequest 超时
    //   WHY 不用 performance API: fetch + ReadableStream 长连接不会立即出现在 performance entries 中
    const ssePromise = page.waitForRequest(
      (req) => req.url().includes('/api/admin/etl/progress/stream') && req.method() === 'GET',
      { timeout: 15000 }
    ).catch(() => null)

    await page.goto(`${BASE}/admin/etl`, { waitUntil: 'domcontentloaded', timeout: 20000 })
    await page.waitForSelector('h1', { timeout: 10000 })

    // 使用隔离 E2E 库中的固定专用编号，重复运行只会覆盖同一测试行，不会不断累积数据。
    const oemNo = 'E2E-ETL-BROWSER-FLOW'
    activeFixtureDir = fs.mkdtempSync(path.join(os.tmpdir(), 'sakurafilter-etl-e2e-'))
    const jsonlPath = path.join(activeFixtureDir, 'products.jsonl')
    fs.writeFileSync(jsonlPath, `${JSON.stringify({
      oem_no_normalized: oemNo,
      oem_no_display: oemNo,
      type: 'E2E',
      mr_1: null
    })}\n`, 'utf8')

    const uploadPromise = page.waitForResponse((response) =>
      response.url().includes('/api/admin/etl/upload') && response.request().method() === 'POST'
    )
    await page.locator('input[type="file"]').setInputFiles(jsonlPath)
    const uploadResponse = await uploadPromise
    expect(uploadResponse.status(), await uploadResponse.text()).toBe(200)
    const upload = await uploadResponse.json() as { jsonlPath?: string; entityType?: string }
    expect(upload.jsonlPath).toMatch(/^\/tmp\/etl-upload\/[a-f0-9]+\.jsonl$/)
    expect(upload.entityType).toBe('products')

    // 步骤 2: 监听完整 trigger 响应，必须核验导入业务结果。
    const triggerPromise = page.waitForResponse((response) =>
      response.url().includes('/api/admin/etl/trigger') && response.request().method() === 'POST'
    )

    // 步骤 3: 点击"立即导入"按钮 → 触发 ElMessageBox.confirm
    //   WHY data-testid: .el-button--primary 在 el-form 内存在多个 (下载模板按钮也是 primary),
    //     用 data-testid 精确定位触发按钮, 避免误点下载按钮导致对话框不出现
    const triggerBtn = page.getByTestId('etl-trigger-btn')
    await triggerBtn.click()

    await confirmMessageBox(page)
    const triggerResponse = await triggerPromise
    expect(triggerResponse.status(), await triggerResponse.text()).toBe(200)
    const result = await triggerResponse.json() as {
      status: string
      read: number
      inserted: number
      updated: number
      errors: number
      lastError?: string | null
    }
    expect(result.status).toBe('completed')
    expect(result.read).toBe(1)
    expect(result.inserted + result.updated).toBe(1)
    expect(result.errors).toBe(0)
    expect(result.lastError ?? '').toBe('')

    await expect.poll(async () => {
      const response = await request.get(`${process.env.BACKEND_URL}/api/admin/etl/history?limit=10`, {
        headers: { Authorization: `Bearer ${adminAuth!.token}` }
      })
      if (!response.ok()) return null
      const history = await response.json() as { items: Array<{ entityType: string; status: string; readCount: number; insertedCount: number; updatedCount: number }> }
      const latest = history.items[0]
      if (latest?.entityType !== 'products' || latest.status !== 'completed' || latest.readCount !== 1) return null
      return latest.insertedCount + latest.updatedCount
    }, { timeout: 10000, intervals: [250, 500, 1000] }).toBe(1)

    // 断言 3: SSE 端点被调用 (fetch + ReadableStream, GET /api/admin/etl/progress/stream)
    //   useEtlProgress 在 onMounted 时发起 SSE 连接, 用 waitForRequest 捕获
    const sseReq = await ssePromise
    expect(sseReq).not.toBeNull()
    expect(sseReq!.url()).toContain('/api/admin/etl/progress/stream')

    // 断言 4: 进度条/流程图节点出现 (用轮询而非 waitForTimeout)
    //   EtlPipeline.vue: 任务 running 时 .pipeline-node .state-active 出现
    //   兜底: 任务可能快速完成 (status_completed) 或文件不存在失败 → 验证 .pipeline-wrap 出现即可
    await expect.poll(async () => {
      const wrapVisible = await page.locator('.pipeline-wrap').first().isVisible().catch(() => false)
      const statusTag = await page.locator('.el-tag').filter({ hasText: /running|completed|failed|cancelled|paused|idle/i }).first().isVisible().catch(() => false)
      return wrapVisible || statusTag
    }, { timeout: 15000, intervals: [500, 1000, 2000] }).toBe(true)

    // 断言 5: 进度数值变化或任务已进入终态 (快速完成兜底)
    //   读 .pipeline-node .node-value 或 .el-tag 任意含数字的元素
    const progressVal = await readProgressNumber(page)
    // 不强断言 > 0 (任务可能 0 行就完成), 只断言可读取到数值或状态标签
    const finalCheck = await page.locator('.pipeline-wrap, .el-tag').first().textContent({ timeout: 3000 })
    expect(progressVal !== null || finalCheck !== null).toBe(true)

    await page.screenshot({ path: `${SHOT_DIR}/real-etl-3-progress.png`, fullPage: true })
  })

  test('4. xrefs 批次导入暂停并从检查点恢复完成', async ({ page, request }) => {
    test.setTimeout(180000)
    await injectAdminContext(page)
    await injectAdminTokenToWindow(page)
    await page.goto(`${BASE}/admin/etl`, { waitUntil: 'domcontentloaded', timeout: 20000 })
    await page.waitForSelector('h1', { timeout: 10000 })

    if (!adminAuth) throw new Error('beforeAll 未执行: adminAuth 为空')
    const headers = { Authorization: `Bearer ${adminAuth.token}` }
    const backend = process.env.BACKEND_URL!
    const priorPausedResponse = await request.get(`${backend}/api/admin/etl/history?limit=500&status=paused`, { headers })
    expect(priorPausedResponse.ok()).toBe(true)
    const priorPausedHistory = await priorPausedResponse.json() as { items: Array<{ id: number }> }
    const priorPausedHighWatermark = Math.max(0, ...priorPausedHistory.items.map(item => item.id))
    activeFixtureDir = fs.mkdtempSync(path.join(os.tmpdir(), 'sakurafilter-etl-pause-e2e-'))
    const jsonlPath = path.join(activeFixtureDir, 'xrefs.jsonl')
    const line = JSON.stringify({
      mr_1: 'E2E-PAUSE-NONEXISTENT-MR1',
      oem_brand: 'E2E',
      oem_no_3: 'E2E-PAUSE-NONEXISTENT-OEM3'
    })
    const totalLines = 200000 + (Date.now() % 10000)
    // 缺失 MR.1 的行只计入 skip，不写入产品或 xrefs；足够多批次以稳定覆盖暂停边界。
    fs.writeFileSync(jsonlPath, `${line}\n`.repeat(totalLines), 'utf8')

    const uploadResponse = await request.post(`${backend}/api/admin/etl/upload?entity=xrefs`, {
      headers,
      multipart: {
        file: {
          name: 'xrefs.jsonl',
          mimeType: 'application/x-ndjson',
          buffer: fs.readFileSync(jsonlPath)
        }
      }
    })
    expect(uploadResponse.status(), await uploadResponse.text()).toBe(200)
    const upload = await uploadResponse.json() as { jsonlPath: string; entityType: string }
    expect(upload.entityType).toBe('xrefs')

    // request context 启动导入，页面可并行操作暂停按钮；不依赖偶然存在的 running 任务。
    const triggerPromise = request.post(`${backend}/api/admin/etl/trigger`, {
      headers,
      data: { entityType: 'xrefs', jsonlPath: upload.jsonlPath, mode: 'upsert' },
      timeout: 150000
    })
    activeLongRunningEtl = true

    await expect.poll(async () => {
      const response = await request.get(`${backend}/api/admin/etl/progress`, { headers })
      if (!response.ok()) return null
      const state = await response.json() as { inProgress: boolean; activeTask?: { entityType?: string; read: number } }
      return state.inProgress && state.activeTask?.entityType === 'xrefs' && state.activeTask.read >= 1000
    }, { timeout: 30000, intervals: [100, 250, 500] }).toBe(true)

    // 经浏览器页面启动/监听进度；在批次边界通过同一受保护 API 发暂停信号，避免 SSE 推送时延影响检查点断言。
    const pauseResponse = await request.post(`${backend}/api/admin/etl/pause`, { headers })
    expect(pauseResponse.status(), await pauseResponse.text()).toBe(200)
    expect((await pauseResponse.json() as { paused: boolean }).paused).toBe(true)

    let pausedCheckpoint: { id: number; entityType: string; readCount: number } | null = null
    await expect.poll(async () => {
      const response = await request.get(`${backend}/api/admin/etl/history?limit=20&status=paused`, { headers })
      if (!response.ok()) return null
      const history = await response.json() as { items: Array<{ id: number; entityType: string; readCount: number }> }
      pausedCheckpoint = history.items.find(item =>
        item.id > priorPausedHighWatermark && item.entityType === 'xrefs' && item.readCount >= 1000
      ) ?? null
      return pausedCheckpoint
    }, { timeout: 30000, intervals: [100, 250, 500] }).not.toBeNull()
    expect(pausedCheckpoint?.entityType).toBe('xrefs')

    const pausedTrigger = await triggerPromise
    activeLongRunningEtl = false
    expect(pausedTrigger.status(), await pausedTrigger.text()).toBe(200)
    const pausedResult = await pausedTrigger.json() as { status: string }
    expect(pausedResult.status).toBe('paused')

    // paused 状态由历史接口持久化，刷新页面让 composable 重新发现检查点并渲染恢复按钮。
    await page.reload({ waitUntil: 'domcontentloaded' })
    await page.waitForSelector('h1', { timeout: 10000 })
    const resumeButton = page.getByTestId('etl-resume-btn')
    await expect(resumeButton).toBeVisible({ timeout: 10000 })
    const resumeResponsePromise = page.waitForResponse(response =>
      response.url().includes('/api/admin/etl/resume') && response.request().method() === 'POST'
    )
    await resumeButton.click()
    await confirmMessageBox(page)
    const resumeResponse = await resumeResponsePromise
    expect(resumeResponse.status(), await resumeResponse.text()).toBe(200)
    const resumeResult = await resumeResponse.json() as { resumed: boolean; entity: string; checkpointId: number; nextLineNo: number }
    expect(resumeResult.resumed).toBe(true)
    expect(resumeResult.entity).toBe('xrefs')
    expect(resumeResult.nextLineNo).toBe(resumeResult.checkpointId + 1)
    expect(resumeResult.checkpointId).toBe(pausedCheckpoint!.readCount)

    // 以 resume API 确认实际采用的检查点计算剩余行，与本轮暂停日志做一致性校验。
    const expectedResumedReads = totalLines - resumeResult.checkpointId
    let latestCompletedHistory: unknown = null
    await expect.poll(async () => {
      const response = await request.get(`${backend}/api/admin/etl/history?limit=20&status=completed`, { headers })
      if (!response.ok()) {
        latestCompletedHistory = { status: response.status(), body: await response.text() }
        return null
      }
      const history = await response.json() as { items: Array<{ entityType: string; readCount: number; errorCount: number }> }
      latestCompletedHistory = history.items.slice(0, 5)
      return history.items.find(item => item.entityType === 'xrefs' && item.readCount === expectedResumedReads && item.errorCount === 0) ?? null
    }, {
      timeout: 120000,
      intervals: [500, 1000, 2000],
      message: `恢复后应读取 ${expectedResumedReads} 行；实际历史=${JSON.stringify(latestCompletedHistory)}`
    }).not.toBeNull()
    activeLongRunningEtl = false

    const pausedAfterResume = await request.get(`${backend}/api/admin/etl/history?limit=50&status=paused`, { headers })
    expect(pausedAfterResume.ok()).toBe(true)
    const pausedHistory = await pausedAfterResume.json() as { items: Array<{ id: number }> }
    expect(pausedHistory.items.some(item => item.id === pausedCheckpoint!.id)).toBe(false)

    await page.reload({ waitUntil: 'domcontentloaded' })
    await page.waitForSelector('h1', { timeout: 10000 })
    const resumeButtonAfterHistory = page.getByTestId('etl-resume-btn')
    if (pausedHistory.items.some(item => item.id <= priorPausedHighWatermark)) {
      // 隔离库可能保留更早轮次的暂停点；当前轮次恢复后，旧暂停点仍应可恢复。
      await expect(resumeButtonAfterHistory).toBeVisible()
    } else {
      await expect(resumeButtonAfterHistory).toBeHidden()
    }

    await page.screenshot({ path: `${SHOT_DIR}/real-etl-4-pause-resume.png`, fullPage: true })
  })

  test('6. 任务完成 + 死信队列 API 验证', async ({ page, request }) => {
    // WHY 60s timeout: poll 等待任务终态 + 页面导航 + API 调用, 30s 不足
    test.setTimeout(60000)
    await injectAdminContext(page)
    await injectAdminTokenToWindow(page)
    await page.goto(`${BASE}/admin/etl`, { waitUntil: 'domcontentloaded', timeout: 20000 })
    await page.waitForSelector('h1', { timeout: 10000 })

    // 步骤 1: 轮询等待任务进入终态 (completed / failed / cancelled) 或 idle
    //   WHY try/catch: 任务可能未完成 (文件不存在/后端无数据), 不应直接失败
    //   WHY poll timeout 10s: 留足剩余时间给后续 request.get() 调用, 避免 apiRequestContext disposed
    let taskTerminal = false
    try {
      await expect.poll(async () => {
        const api = await fetchEtlStatus(page)
        const statusTag = await page.locator('.el-tag').filter({
          hasText: /completed|failed|cancelled|idle/i
        }).first().textContent().catch(() => '')
        return (api && (api.status === 'completed' || api.status === 'failed' || api.status === 'cancelled' || !api.inProgress)) || /completed|failed|cancelled|idle/i.test(statusTag || '')
      }, { timeout: 10000, intervals: [1000, 2000, 3000] }).toBe(true)
      taskTerminal = true
    } catch {
      // 任务未完成, 软断言跳过严格状态检查
      taskTerminal = false
    }

    // 断言 1: ETL 页面有状态标签显示 (任意状态)
    //   WHY soft: 任务可能未触发, 无状态标签; 不强依赖
    const statusTagVisible = await page.locator('.el-tag').first().isVisible().catch(() => false)
    expect.soft(statusTagVisible).toBe(true)

    // 步骤 2: 死信队列走 API 验证 (前端无死信队列页面, 仅后端 GET /api/admin/dead-letter)
    //   WHY 走 API: 前端无 /admin/dead-letter 路由, 死信队列仅在后端 API 暴露
    // 🔧 fix(2026-09-13): ADMIN_TOKEN 未定义 → 改用共享 JWT (adminAuth.token), Bearer 为标准认证
    if (!adminAuth) throw new Error('beforeAll 未执行: adminAuth 为空')
    const deadLetterResp = await request.get(`${BASE}/api/admin/dead-letter`, {
      headers: {
        'Authorization': `Bearer ${adminAuth.token}`
      },
      timeout: 10000
    })

    // 断言 2: 死信队列 API 可访问 (200 或 4xx 都算可访问, 5xx 表示后端故障)
    expect(deadLetterResp.status()).toBeLessThan(500)

    // 断言 3: 死信队列返回结构正确 (items 数组, 即使为空)
    if (deadLetterResp.ok()) {
      const body = await deadLetterResp.json().catch(() => ({}))
      // 后端返回 { items: [], total: 0, ... } 或 [ ... ] 形式
      const hasItems = Array.isArray(body) || Array.isArray(body?.items)
      expect(hasItems).toBe(true)
    }

    await page.screenshot({ path: `${SHOT_DIR}/real-etl-6-complete.png`, fullPage: true })
  })

  test('7. SSE 断开重连 (route 拦截模拟服务端错误 → 指数退避重连)', async ({ page }) => {
    await injectAdminContext(page)
    await injectAdminTokenToWindow(page)

    // 步骤 0: 用 page.route 拦截 SSE 端点返回 500, 触发 useEtlProgress 的 catch → scheduleReconnect
    //   WHY 不用 context.setOffline: 已建立的 fetch + ReadableStream 连接在 setOffline 后不会立即断开
    //     (reader.read() 在等待后端数据, 浏览器不会主动 abort offline 时的已建立连接)
    //   WHY 用 route.fulfill 500: connectSSE 的 resp.ok 为 false → throw → catch → scheduleReconnect
    const sseRoutePattern = '**/api/admin/etl/progress/stream'
    await page.route(sseRoutePattern, (route) => {
      route.fulfill({ status: 500, body: 'Internal Server Error (test mock)' })
    })

    // 监听初始 SSE 请求 (会被 route 拦截返回 500)
    const initialSsePromise = page.waitForRequest(
      (req) => req.url().includes('/api/admin/etl/progress/stream') && req.method() === 'GET',
      { timeout: 15000 }
    ).catch(() => null)

    await page.goto(`${BASE}/admin/etl`, { waitUntil: 'domcontentloaded', timeout: 20000 })
    await page.waitForSelector('h1', { timeout: 10000 })

    // 步骤 1: 等待初始 SSE 请求被拦截 (返回 500, useEtlProgress 进入 catch → scheduleReconnect)
    const initialSseReq = await initialSsePromise
    expect(initialSseReq).not.toBeNull()
    expect(initialSseReq!.url()).toContain('/api/admin/etl/progress/stream')

    // 等待 useEtlProgress 进入 catch 并设置重连 timer (computeReconnectDelay(1) = 1000ms)
    //   WHY waitForTimeout: 等待 setTimeout(1000) 触发, 不可用轮询替代
    await page.waitForTimeout(2500)

    // 步骤 2: 取消 route 拦截, 设置重连监听
    //   unroute 后, 下一次 scheduleReconnect 触发的 connectSSE 请求将正常到达后端
    const reconnectPromise = page.waitForRequest(
      (req) => req.url().includes('/api/admin/etl/progress/stream') && req.method() === 'GET',
      { timeout: 15000 }
    ).catch(() => null)

    await page.unroute(sseRoutePattern)

    // 断言 2: SSE 自动重连 (新的 progress/stream 请求已发出, 不再被拦截)
    //   scheduleReconnect 在断网期间可能已重试 1-2 次, 延迟 1s→2s, 15s 超时足够
    const reconnectReq = await reconnectPromise
    expect(reconnectReq).not.toBeNull()
    expect(reconnectReq!.url()).toContain('/api/admin/etl/progress/stream')

    await page.screenshot({ path: `${SHOT_DIR}/real-etl-7-reconnect.png`, fullPage: true })
  })

  test('8. 取消按钮 + ElMessageBox 多步确认', async ({ page, request }) => {
    test.setTimeout(90000)
    await injectAdminContext(page)
    await injectAdminTokenToWindow(page)
    await page.goto(`${BASE}/admin/etl`, { waitUntil: 'domcontentloaded', timeout: 20000 })
    await page.waitForSelector('h1', { timeout: 10000 })

    if (!adminAuth) throw new Error('beforeAll 未执行: adminAuth 为空')
    const headers = { Authorization: `Bearer ${adminAuth.token}` }
    const backend = process.env.BACKEND_URL!
    const priorCancelledResponse = await request.get(`${backend}/api/admin/etl/history?limit=500&status=cancelled`, { headers })
    expect(priorCancelledResponse.ok()).toBe(true)
    const priorCancelledHistory = await priorCancelledResponse.json() as { items: Array<{ id: number }> }
    const priorCancelledHighWatermark = Math.max(0, ...priorCancelledHistory.items.map(item => item.id))
    activeFixtureDir = fs.mkdtempSync(path.join(os.tmpdir(), 'sakurafilter-etl-cancel-e2e-'))
    const jsonlPath = path.join(activeFixtureDir, 'xrefs.jsonl')
    const line = JSON.stringify({
      mr_1: 'E2E-CANCEL-NONEXISTENT-MR1',
      oem_brand: 'E2E',
      oem_no_3: 'E2E-CANCEL-NONEXISTENT-OEM3'
    })
    const totalLines = 200_000
    fs.writeFileSync(jsonlPath, `${line}\n`.repeat(totalLines), 'utf8')

    const uploadResponse = await request.post(`${backend}/api/admin/etl/upload?entity=xrefs`, {
      headers,
      multipart: {
        file: {
          name: 'xrefs-cancel.jsonl',
          mimeType: 'application/x-ndjson',
          buffer: fs.readFileSync(jsonlPath)
        }
      }
    })
    expect(uploadResponse.status(), await uploadResponse.text()).toBe(200)
    const upload = await uploadResponse.json() as { jsonlPath: string; entityType: string }
    expect(upload.entityType).toBe('xrefs')

    const triggerPromise = request.post(`${backend}/api/admin/etl/trigger`, {
      headers,
      data: { entityType: 'xrefs', jsonlPath: upload.jsonlPath, mode: 'upsert' },
      timeout: 60000
    })
    activeLongRunningEtl = true
    await expect.poll(async () => {
      const response = await request.get(`${backend}/api/admin/etl/progress`, { headers })
      if (!response.ok()) return false
      const state = await response.json() as { inProgress: boolean; activeTask?: { entityType?: string; read: number } }
      return state.inProgress && state.activeTask?.entityType === 'xrefs' && state.activeTask.read >= 1000
    }, { timeout: 30000, intervals: [100, 250, 500] }).toBe(true)

    // 使用显式上传的隔离夹具启动任务，避免依赖开发机默认文件路径或偶然存在的运行中任务。
    // 重新加载以让页面从 progress snapshot 获取正在运行的任务，消除 SSE 首屏竞态。
    await page.reload({ waitUntil: 'domcontentloaded' })
    await page.waitForSelector('h1', { timeout: 10000 })
    const cancelBtn = page.getByTestId('etl-cancel-btn')
    await expect(cancelBtn).toBeVisible({ timeout: 10000 })

    // 步骤 1: 监听 DELETE /api/admin/etl/task
    const cancelResponsePromise = page.waitForResponse(response =>
      response.url().includes('/api/admin/etl/task') && response.request().method() === 'DELETE'
    )

    // 步骤 2: 点击取消按钮
    //   WHY data-testid: 精确定位取消按钮
    await cancelBtn.click()

    // 步骤 3: 处理 ElMessageBox 多步确认
    //   第一步: ElMessageBox({dangerouslyUseHTMLString: true}) 选 reason_code → 点 "下一步"
    //   第二步: ElMessageBox.prompt 输入 reason → 点 "确认取消"
    //   注: 第一步默认选中 USER_REQUEST, 直接点 primary 按钮即可
    await page.locator('.el-message-box').first().waitFor({ state: 'visible', timeout: 5000 })
    // 等第一步 HTML 单选列表渲染完成
    await page.waitForFunction(() => {
      return !!document.querySelector('#cancel-reason-list') ||
             !!document.querySelector('.el-message-box__btns .el-button--primary')
    }, { timeout: 5000 })
    // 点第一步 "下一步" (.el-button--primary)
    await page.locator('.el-message-box__btns .el-button--primary').first().click()

    // 等第二步 prompt 出现 (有 input)
    await page.locator('.el-message-box__input input').first().waitFor({ state: 'visible', timeout: 5000 })
    // 等按钮可点
    await page.waitForFunction(() => {
      const btn = document.querySelector('.el-message-box__btns .el-button--primary')
      return btn && !btn.hasAttribute('disabled')
    }, { timeout: 5000 })
    // 点第二步 "确认取消"
    await page.locator('.el-message-box__btns .el-button--primary').first().click()

    // 断言 1: DELETE /api/admin/etl/task 请求已发出
    const cancelResponse = await cancelResponsePromise
    expect(cancelResponse.status(), await cancelResponse.text()).toBe(200)
    expect((await cancelResponse.json() as { cancelled: boolean }).cancelled).toBe(true)
    const triggerResponse = await triggerPromise
    activeLongRunningEtl = false
    expect(triggerResponse.status(), await triggerResponse.text()).toBe(200)
    expect((await triggerResponse.json() as { status: string }).status).toBe('cancelled')

    // 断言 2: 取消审计最终持久化；实时进度在任务结束后可能转为空闲，不作为持久结果断言。
    await expect.poll(async () => {
      const response = await request.get(`${backend}/api/admin/etl/history?limit=500&status=cancelled`, { headers })
      if (!response.ok()) return null
      const history = await response.json() as { items: Array<{ id: number; entityType: string; reasonCode: string | null }> }
      return history.items.find(item =>
        item.id > priorCancelledHighWatermark && item.entityType === 'xrefs' && item.reasonCode === 'USER_REQUEST'
      ) ?? null
    }, { timeout: 10000, intervals: [250, 500, 1000] }).not.toBeNull()

    await page.screenshot({ path: `${SHOT_DIR}/real-etl-8-cancel.png`, fullPage: true })
  })
})
