import { describe, expect, it } from 'vitest'
import fs from 'node:fs'
import path from 'node:path'

const readSource = (relativePath: string) =>
  fs.readFileSync(path.resolve(__dirname, '../../src', relativePath), 'utf8')

describe('后台机型树与帮助文案契约', () => {
  it('机型树叶子字段匹配后端显式 snake_case JSON 契约', () => {
    const types = readSource('api/types.ts')
    const view = readSource('views/admin/AdminMachinesView.vue')
    const modelNode = types.slice(types.indexOf('export interface MachineModelNode'), types.indexOf('export interface MachineBrandNode'))
    const treeMapping = view.slice(view.indexOf('const treeNodes = computed'), view.indexOf('// 统计叶子节点'))

    expect(modelNode).toContain('machine_id: number')
    expect(modelNode).toContain('model_name: string')
    expect(treeMapping).toContain('m.machine_id')
    expect(treeMapping).toContain('m.model_name')
    expect(treeMapping).not.toContain('m.machineId')
    expect(treeMapping).not.toContain('m.modelName')
  })

  it('中英文后台帮助不得发布示例管理员口令', () => {
    const locales = ['i18n/locales/zh-CN.ts', 'i18n/locales/en-US.ts'].map(readSource)

    for (const locale of locales) {
      const helpStep = locale.match(/quick_start_step1:\s*(['"`])((?:\\.|(?!\1).)*)\1/)
      expect(helpStep).not.toBeNull()
      expect(helpStep?.[2]).not.toMatch(/Admin(?:\{'@'\}|@)2026|Operator(?:\{'@'\}|@)2026/)
    }
  })
})
