import { describe, expect, it } from 'vitest'
import fs from 'node:fs'
import path from 'node:path'

const read = (rel: string) => fs.readFileSync(path.resolve(__dirname, '../..', rel), 'utf8')

describe('后台登录失败反馈（2027-01-01 客户行程实测）', () => {
  const api = read('src/api/index.ts')
  const loginView = read('src/views/LoginView.vue')

  it('登录请求抑制拦截器通用 toast，避免把密码错误提示成「请检查网络」', () => {
    const start = api.indexOf('login(username: string')
    const call = api.slice(start, api.indexOf('turnstileConfig()', start))
    expect(call).toContain("http.post('/auth/login'")
    expect(call).toContain('suppressErrorToast: true')
  })

  it('登录页按后端 errorCode 在内联提示展示「用户名或密码错误」等准确原因', () => {
    expect(loginView).toContain("ERR_AUTH_FAILED: 'auth.authFailed'")
    expect(loginView).toContain('v-if="errorMsg"')
  })
})
