import { describe, expect, it } from 'vitest'
import fs from 'node:fs'
import path from 'node:path'

const read = (relative: string) => fs.readFileSync(path.resolve(__dirname, '../..', relative), 'utf8')

describe('死按钮 / 占位措辞静态守卫契约（ADR #86）', () => {
  const guard = read('../scripts/verify-frontend-no-placeholder.py')
  const workflow = read('../.github/workflows/frontend-audit-regression.yml')

  it('守卫脚本覆盖死按钮、过时措辞与自检防静默失效', () => {
    expect(guard).toContain('ElMessage\\.(?:info|warning)')
    expect(guard).toContain('PLACEHOLDER_RE')
    expect(guard).toContain('def self_test()')
    expect(guard).toContain('GUARD SELF-TEST ERROR')
  })

  it('审计工作流在无 paths 过滤的每次 push 上执行该守卫', () => {
    expect(workflow).toContain('python scripts/verify-frontend-no-placeholder.py')
    expect(workflow).toContain('Verify no dead placeholder buttons or stale copy')
    // 自托管 runner 服务 PATH 无 python，须显式配置 setup-python (见 ADR #86 首次 CI 实测)
    expect(workflow).toContain('uses: actions/setup-python@v5')
    // 守卫位于 Detect frontend changes 之前，不随前端变更检测被跳过
    expect(workflow.indexOf('- name: Verify no dead placeholder buttons or stale copy')).toBeLessThan(
      workflow.indexOf('- name: Detect frontend changes')
    )
  })

  it('双语字典不含「接入后开放 / 待接入 / coming soon」类过时占位措辞', () => {
    for (const locale of ['src/i18n/locales/zh-CN.ts', 'src/i18n/locales/en-US.ts']) {
      const text = read(locale)
      expect(text).not.toMatch(/接入后开放|待接入|尚未开放|暂未开放|即将开放|敬请期待|coming soon/i)
      expect(text).not.toMatch(/pending integration|not yet (?:open|available|implemented)/i)
    }
  })
})
