import { describe, expect, it } from 'vitest'
import fs from 'node:fs'
import path from 'node:path'

const readSrc = (relativePath: string) =>
  fs.readFileSync(path.resolve(__dirname, '../../src', relativePath), 'utf8')
const readRepo = (relativePath: string) =>
  fs.readFileSync(path.resolve(__dirname, '../../../', relativePath), 'utf8')

/**
 * 搜索端点契约 (2026-12-08)
 *
 * 背景: CI 的 OpenAPI types drift 检查在 220db1a 上报错, 表面是"类型文件没同步",
 *   实际暴露的是**前端请求的端点与类型名不一致**这套长期混乱:
 *   - `searchApi.aggregate` 打的是 POST /api/public/oem-catalog/search
 *     (后端 DTO = CatalogSearchRequest), 不是 POST /api/public/search/aggregate;
 *   - 但前端入参类型仍叫 AggregateSearchRequest, 于是 12-07 给目录端点补 MachineName 时,
 *     有人把 machineName 加进了 generated-types 的 AggregateSearchRequest(错位置),
 *     而真正支持的 CatalogSearchRequest 反而缺字段。
 *
 * 本测试锁死三件事, 防止"改了一边、另一边静默失效":
 *   a) 前端请求的真实 URL;
 *   b) generated-types 与后端两个 DTO 的字段归属;
 *   c) 机型类型/第 4 组尺寸这些"目录侧独有"的字段不得漂回旧端点。
 */
describe('搜索端点与 DTO 字段归属契约', () => {
  it('searchApi.aggregate 必须打到 /public/oem-catalog/search', () => {
    const api = readSrc('api/index.ts')
    // 取 aggregate( 定义后紧跟的那段, 避免匹配到注释里的旧路径
    const idx = api.indexOf('  aggregate(')
    expect(idx, 'api/index.ts 里找不到 searchApi.aggregate 定义').toBeGreaterThan(-1)
    const slice = api.slice(idx, idx + 400)
    expect(slice).toContain("'/public/oem-catalog/search'")
    expect(slice).not.toContain("'/public/search/aggregate'")
  })

  it('generated-types 的 CatalogSearchRequest 必须含 machineName / d4 / h4', () => {
    const gen = readSrc('api/generated-types.ts')
    const start = gen.indexOf('export interface CatalogSearchRequest {')
    expect(start).toBeGreaterThan(-1)
    const block = gen.slice(start, gen.indexOf('}', start))
    for (const f of ['machineName', 'd4', 'h4']) {
      expect(block, `CatalogSearchRequest 缺 ${f}`).toContain(`${f}?:`)
    }
  })

  it('generated-types 的 AggregateSearchRequest 不得含 machineName', () => {
    // 回归守卫: 该字段是历史残留, 后端 AggregateSearchRequest 里没有;
    //   再出现就意味着又有人对着"名字"而不是"实际端点"改类型。
    const gen = readSrc('api/generated-types.ts')
    const start = gen.indexOf('export interface AggregateSearchRequest {')
    expect(start).toBeGreaterThan(-1)
    const block = gen.slice(start, gen.indexOf('}', start))
    expect(block).not.toContain('machineName')
  })

  it('后端两个 DTO 的字段归属与生成类型一致', () => {
    const catalogDto = readRepo(
      'backend/src/SakuraFilter.Api/Endpoints/PublicOemCatalogEndpoints.cs'
    )
    const catalogStart = catalogDto.indexOf('public sealed record CatalogSearchRequest(')
    expect(catalogStart).toBeGreaterThan(-1)
    const catalogBlock = catalogDto.slice(catalogStart, catalogDto.indexOf(');', catalogStart))
    for (const f of ['MachineName', 'D4', 'H4']) {
      expect(catalogBlock, `后端 CatalogSearchRequest 缺 ${f}`).toContain(f)
    }

    const aggregateDto = readRepo('backend/src/SakuraFilter.Core/DTOs/AggregateSearchDto.cs')
    const aggStart = aggregateDto.indexOf('public record AggregateSearchRequest(')
    expect(aggStart).toBeGreaterThan(-1)
    const aggBlock = aggregateDto.slice(aggStart, aggregateDto.indexOf(');', aggStart))
    expect(aggBlock).not.toContain('MachineName')
  })
})
