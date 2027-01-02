// 回归守卫: 禁止把 t('...') 调用包进模板字符串（会原样渲染 `t('x', {...})` 而不是译文）
//   WHY: AdminUsersView 的「编辑用户 / 重置密码」弹窗标题曾写成 :title="`t('...', { user })`"，
//     客户/管理员看到的是原始调用文本。按下例：属性绑定里以反引号开头且紧跟 t( 即判定为错误写法。
import { describe, expect, it } from 'vitest'
import { readFileSync, readdirSync, statSync } from 'node:fs'
import { join, relative, resolve } from 'node:path'

function walk(dir: string, out: string[] = []): string[] {
  for (const name of readdirSync(dir)) {
    const full = join(dir, name)
    if (statSync(full).isDirectory()) walk(full, out)
    else if (full.endsWith('.vue')) out.push(full)
  }
  return out
}

const SRC = resolve(__dirname, '../../src')

describe('i18n 模板守卫', () => {
  it('属性绑定不得把 t() 包进模板字符串', () => {
    const bad: string[] = []
    for (const file of walk(SRC)) {
      const lines = readFileSync(file, 'utf8').split(/\r?\n/)
      lines.forEach((line, idx) => {
        // :attr="`t('..." / :title="`t(...)" 等属性绑定形式
        if (/:\w[\w-]*="`t\(/.test(line)) bad.push(`${relative(SRC, file)}:${idx + 1}`)
      })
    }
    expect(bad).toEqual([])
  })
})
