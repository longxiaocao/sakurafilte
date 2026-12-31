import { describe, expect, it } from 'vitest'
import fs from 'node:fs'
import path from 'node:path'

const read = (relative: string) => fs.readFileSync(path.resolve(__dirname, '../..', relative), 'utf8')

describe('catalog 单一真相源写边界（收口守卫）', () => {
  const adminView = read('src/views/admin/AdminProductsView.vue')
  const formView = read('src/views/admin/AdminProductFormView.vue')
  const api = read('src/api/index.ts')
  const manualCreate = read('../backend/src/SakuraFilter.Api/Endpoints/AdminOemCatalogEndpoints.cs')
  const migration064 = read('../backend/migrations/064_catalog_manual_products.sql')
  const migration065 = read('../backend/migrations/065_catalog_override_public_sync.sql')
  const guardScript = read('../scripts/check-catalog-public-consistency.sh')
  const httpUtil = read('src/utils/http.ts')

  it('客户可达的后台产品管理页全部走 catalog 写接口，不反向写 public', () => {
    // 主列表查看/编辑抽屉、批量结果快捷添加、目录图片均读/写 catalog
    expect(adminView).toContain('oemCatalogApi.detail(')
    expect(adminView).toContain('oemCatalogApi.updateOverride(')
    expect(adminView).toContain('oemCatalogApi.uploadImage(')
    expect(adminView).not.toContain('adminProductApi.create(')
    expect(adminView).not.toContain('adminProductApi.update(')
    expect(adminView).not.toContain('adminProductApi.remove(')
  })

  it('ADR #69 阶段 D-2：快捷添加只写 catalog；旧产品写端点、旧图片写端点与旧表单路由已下线', () => {
    const endpoints = read('../backend/src/SakuraFilter.Api/Endpoints/AdminProductEndpoints.cs')
    const apiCode = endpoints.replace(/\/\*[\s\S]*?\*\//g, '').replace(/(^|[^:])\/\/.*$/gm, '$1')
    const router = read('src/router/index.ts')

    // 表单组件：只调目录创建/上传，不再引用旧写 API、旧图片 API 或编辑态
    expect(formView).toContain('await oemCatalogApi.create(payload, \'admin\')')
    expect(formView).toContain('await oemCatalogApi.uploadImage(anchor')
    // 以界面可见的 OEM 2 为优先锚点，留空时以 MR.1 为锚点，避免改号后仍按原粘贴值落库
    expect(formView).toContain("oemNo1: form.oem2?.trim() || form.mr1?.trim() || ''")
    expect(formView).toContain('validXrefs')
    expect(formView).not.toContain('adminProductApi')
    expect(formView).not.toContain('imageApi')
    expect(formView).not.toContain('props.embedded')
    expect(formView).not.toContain('isEdit')

    // API 契约层：旧写方法与整个 imageApi 已删除，只保留只读查询；目录写接口仍在
    const adminApiBlock = api.slice(api.indexOf('export const adminProductApi = {'), api.indexOf('// ===== V2 Task 2.2.7'))
    expect(adminApiBlock).toContain('search(')
    expect(adminApiBlock).toContain('get(')
    expect(adminApiBlock).not.toMatch(/\b(?:create|update|discontinue|restore)\s*\(/)
    expect(api).not.toContain('export const imageApi')
    expect(api).toContain("http.post('/admin/oem-catalog/products'")
    expect(api).toContain('/admin/oem-catalog/products/images/')

    // 后端：旧产品写端点与旧图片写端点全部移除，只读端点保留
    expect(apiCode).not.toMatch(/group\.MapPost\("\/"/)
    expect(apiCode).not.toContain('group.MapPut(')
    expect(apiCode).not.toContain('group.MapDelete(')
    expect(apiCode).not.toContain('images/primary')
    expect(apiCode).not.toContain('images/detail')
    expect(apiCode).not.toContain('/dimension')
    expect(apiCode).not.toContain('import-folder')
    expect(apiCode).not.toContain('/restore')
    expect(apiCode).toContain('group.MapGet("/"')
    expect(apiCode).toContain('group.MapGet("/search"')
    expect(apiCode).toContain('RequireAuthorization("ReadOnly")')

    // 路由：旧表单路由退役为回主列表重定向，不再挂载 AdminProductFormView
    expect(router).toContain("path: '/admin/products/new'")
    expect(router).toContain("path: '/admin/products/:id(\\\\d+)/edit'")
    expect(router).not.toContain("import('@/views/admin/AdminProductFormView.vue')")
    expect(router).not.toContain('AdminProductNew')
    expect(router).not.toContain('AdminProductEdit')

    // 产品列表页：旧版非目录行只提示只读说明，不再跳旧编辑路由
    expect(adminView).not.toContain("router.push(`/admin/products/${row.id}/edit`)")
    expect(adminView).toContain("t('admin.productsview.string.legacy_product_readonly')")

    // 右上角「新增产品」直接打开以 OEM NO 1 为锚点的快捷添加弹窗，不再弹「尚未开放」占位提示
    expect(adminView).toContain('data-testid="admin-new-product-btn"')
    expect(adminView).toMatch(/function newProduct\(\)\s*\{[\s\S]*?quickAddSourceOem\.value = ''[\s\S]*?quickAddVisible\.value = true/)
    expect(adminView).not.toContain('oem_dir_notice')
    for (const locale of ['zh-CN.ts', 'en-US.ts']) {
      expect(read(`src/i18n/locales/${locale}`)).not.toContain('oem_dir_notice')
    }
  })

  it('catalog 侧所有写入口同事务同步 public 与 Meili 派生层', () => {
    expect(migration065).toContain('CREATE OR REPLACE FUNCTION catalog.apply_oem_product_override(')
    expect(migration065).toContain('UPDATE public.products p')
    expect(migration065).toContain('INSERT INTO public.search_index_pending')
    expect(migration065).toContain('p.mr_1 IS NULL AND catalog.normalize_oem_no1(COALESCE(p.oem_no_normalized, p.oem_no_display)) = v_oem_key')
    expect(manualCreate).toContain('catalog_manual_create')
    expect(migration064).toContain('__manual_admin__')
  })

  it('一致性巡检脚本只读，不含任何写语句', () => {
    expect(guardScript).toContain('set -euo pipefail')
    expect(guardScript).toContain('FROM catalog.oem_products')
    expect(guardScript).toContain('FROM public.products')
    expect(guardScript).not.toMatch(/\b(DELETE|UPDATE|INSERT|TRUNCATE|DROP|ALTER)\b/)
  })

  it('目录编辑抽屉全字段回填（防止覆盖值被清空）且快捷添加/覆盖保存 409 只弹一条提示', () => {
    // 抽屉提交全量 catalogEditForm，未回填的键会以 null 覆盖已有 override
    const editBlock = adminView.slice(adminView.indexOf('async function editProduct'), adminView.indexOf('async function viewHistory'))
    for (const field of ['productName1', 'type', 'oemBrand', 'oemNo3', 'oem2', 'mediaModel', 'sealingMaterial', 'efficiency1', 'efficiency2', 'remark']) {
      expect(editBlock, `打开目录编辑抽屉必须回填 ${field}`).toContain(`catalogEditForm.${field} = read(`)
    }
    expect(editBlock).toContain("['d1', 'd2', 'd3', 'd4', 'h1', 'h2', 'h3', 'h4', 'd7', 'd8', 'media']")
    expect(editBlock).toContain('catalogEditForm[key] = read(key)')
    // 409 静默：catalog 创建与覆盖保存都由调用方展示业务提示，不改动 legacy 乐观锁行为
    expect(api).toContain("http.post('/admin/oem-catalog/products'")
    expect(api).toContain('suppressConflictToast: true')
    expect(api).toMatch(/updateOverride\([\s\S]*?suppressConflictToast: true/)
    expect(httpUtil).toContain('suppressConflictToast?: boolean')
    expect(httpUtil).toContain('!(status === 409 && cfg?.suppressConflictToast)')
    expect(formView).toContain("ElMessage.error(t('admin.productformview.error.product_already_exists_please'))")
    expect(adminView).toContain("error?.response?.data?.code === 'CATALOG_OVERRIDE_CONFLICT'")
  })

  it('乐观锁靶子已迁至 catalog 覆盖 rowVersion，审计用例不再访问旧产品表单路由', () => {
    const stripComments = (source: string) => source.replace(/\/\*[\s\S]*?\*\//g, '').replace(/(^|[^:])\/\/.*$/gm, '$1')
    const lockSpec = read('tests/e2e/real-optimistic-lock.spec.ts')
    const lockCode = stripComments(lockSpec)
    // 靶子必须打 catalog 覆盖接口 + overrideRowVersion 冲突码，而不是旧 public.products xmin
    expect(lockSpec).toContain('/api/admin/oem-catalog/products/override/')
    expect(lockSpec).toContain('CATALOG_OVERRIDE_CONFLICT')
    expect(lockSpec).toContain('overrideRowVersion')
    expect(lockSpec).toContain('/api/admin/oem-catalog/products/images/')
    expect(lockCode).not.toContain('/api/admin/products/')
    expect(lockCode).not.toMatch(/\/admin\/products\/\$\{[^}]+\}\/edit/)

    // CI 审计用例只允许保留产品管理主列表路由 /admin/products
    const auditedSpecs = [
      'tests/functional/full-route-audit.spec.ts',
      'tests/functional/i18n-cjk-leak-audit.spec.ts',
      'tests/functional/interaction-audit.spec.ts',
      'tests/e2e/deep-flow.spec.ts',
    ]
    for (const spec of auditedSpecs) {
      const code = stripComments(read(spec))
      expect(code, `${spec} 仍访问旧产品表单路由`).not.toMatch(/\/admin\/products\/(?:new\b|\$\{[^}]+\}\/edit|\d+\/edit)/)
      expect(code, `${spec} 仍访问旧产品写接口`).not.toMatch(/\/api\/admin\/products\/(?!search\b|compare\b)/)
    }
  })

  it('ADR #64 阶段 B：图片上传/视觉/临时产品靶子已迁移到 catalog，无旧写端点与旧表单残留', () => {
    const stripComments = (source: string) => source.replace(/\/\*[\s\S]*?\*\//g, '').replace(/(^|[^:])\/\/.*$/gm, '$1')
    // 目录图片上传/删除由抽屉展示单条 detail，拦截器抑制通用弹窗避免重复
    expect(api).toMatch(/uploadImage\([\s\S]*?suppressErrorToast: true/)
    expect(api).toMatch(/removeImage\([\s\S]*?suppressErrorToast: true/)
    expect(httpUtil).toContain('suppressErrorToast?: boolean')
    expect(httpUtil).toContain('notifyError')
    expect(adminView).toContain('ElMessage.error(error?.response?.data?.detail')

    const migratedSpecs = [
      'tests/e2e/admin-product-image-upload.spec.ts',
      'tests/e2e/real-meili-failover.spec.ts',
      'tests/visual/v2-visual-baseline.spec.ts',
      'tests/e2e/helpers/temporary-product.ts',
    ]
    for (const spec of migratedSpecs) {
      const code = stripComments(read(spec))
      expect(code, `${spec} 仍访问旧产品写接口`).not.toMatch(/\/api\/admin\/products\/(?!search\b|compare\b)/)
      expect(code, `${spec} 仍访问旧产品表单路由`).not.toMatch(/\/admin\/products\/(?:new\b|\$\{[^}]+\}\/edit|\d+\/edit)/)
    }
    const imageSpec = read('tests/e2e/admin-product-image-upload.spec.ts')
    expect(imageSpec).toContain('/api/admin/oem-catalog/products/images/')
    const failoverSpec = read('tests/e2e/real-meili-failover.spec.ts')
    expect(failoverSpec).toContain('/api/admin/oem-catalog/products/images/')
    const visualSpec = read('tests/visual/v2-visual-baseline.spec.ts')
    expect(visualSpec).toContain('v2-admin-catalog-edit-drawer.png')
    const tempHelper = read('tests/e2e/helpers/temporary-product.ts')
    expect(tempHelper).toContain('/api/admin/oem-catalog/products')
    expect(tempHelper).toContain('getIsolatedPostgresCleanupTarget')
    expect(tempHelper).toContain('DELETE FROM catalog.oem_products')
    expect(tempHelper).toContain('DELETE FROM public.products')
  })

  it('ADR #67 阶段 C：OEM 3 排序/白名单写路径收敛到 catalog，legacy ETL 边界保持隔离', () => {
    const stripComments = (source: string) => source.replace(/\/\*[\s\S]*?\*\//g, '').replace(/(^|[^:])\/\/.*$/gm, '$1')
    const xrefEndpoints = read('../backend/src/SakuraFilter.Api/Endpoints/AdminXrefReorderEndpoints.cs')
    const xrefCode = stripComments(xrefEndpoints)
    const migration066 = read('../backend/migrations/066_catalog_xref_admin_public_sync.sql')

    // 四个写端点全部经 catalog SQL 函数：白名单/编辑/移除/批量排序
    expect(xrefCode).toContain('catalog.whitelist_admin_xref(')
    expect(xrefCode).toContain('catalog.update_admin_xref(')
    expect(xrefCode).toContain('catalog.remove_admin_xref(')
    expect(xrefCode).toContain('catalog.set_admin_xref_sort_order(')
    // 写路径收敛后，端点自身不得再直接 DML public.cross_references（只可经函数派生同步）
    expect(xrefCode).not.toMatch(/\b(?:INSERT\s+INTO|UPDATE|DELETE\s+FROM)\s+(?:public\.)?cross_references\b/i)
    // 对外契约保持：409 XREF_CONFLICT + search_index_pending 重建入队
    expect(xrefEndpoints).toContain('XREF_CONFLICT')
    expect(xrefEndpoints).toContain("trigger = \"xref_item_change\"")

    // 迁移 066：投影回指列 + catalog 交叉号管理表 + 派生同步函数
    expect(migration066).toContain('ADD COLUMN IF NOT EXISTS catalog_product_id BIGINT')
    expect(migration066).toContain('ADD COLUMN IF NOT EXISTS catalog_xref_id BIGINT')
    expect(migration066).toContain('CREATE TABLE IF NOT EXISTS catalog.oem_cross_reference_admin')
    for (const fn of [
      'catalog.ensure_catalog_xref_for_legacy(',
      'catalog.ensure_catalog_xref(',
      'catalog.sync_public_xref(',
      'catalog.whitelist_admin_xref(',
      'catalog.update_admin_xref(',
      'catalog.remove_admin_xref(',
      'catalog.set_admin_xref_sort_order(',
    ]) {
      expect(migration066, `迁移 066 缺少 ${fn}`).toContain(`FUNCTION ${fn}`)
    }
    // 投影回填以 oem_no_normalized 规范化键匹配，不依赖 Meili 净化后的 mr_1
    expect(migration066).toContain('catalog.normalize_oem_no1(p.oem_no_normalized)')

    // ADR #71: legacy EtlImportService 已退役，正式导入链路不得引用它
    for (const formal of [
      '../backend/src/SakuraFilter.Etl/Staging/StagingImportService.cs',
      '../backend/src/SakuraFilter.Etl/Staging/StagingCleanService.cs',
      '../backend/src/SakuraFilter.Etl/Staging/OemCatalogPublishService.cs',
    ]) {
      expect(read(formal), `${formal} 不得引用 EtlImportService`).not.toContain('EtlImportService')
    }
    const boundaryDoc = read('../docs/legacy-etl-boundary.md')
    expect(boundaryDoc).toContain('/api/admin/xrefs/reorder')
    expect(boundaryDoc).toContain('check-catalog-public-consistency.sh')
    expect(boundaryDoc).toContain('阶段 F：legacy JSONL ETL 正式退役')
  })

  it('ADR #68 正式 OEM 目录导入：新入口只走 staging -> clean -> catalog，与旧 ETL 隔离', () => {
    const stripComments = (source: string) => source.replace(/\/\*[\s\S]*?\*\//g, '').replace(/(^|[^:])\/\/.*$/gm, '$1')
    const endpoints = read('../backend/src/SakuraFilter.Api/Endpoints/AdminOemImportEndpoints.cs')
    expect(endpoints).toContain('/api/admin/oem-import')
    expect(stripComments(endpoints)).toContain('.RequireRateLimiting("etl")')
    expect(stripComments(endpoints)).toContain('.RequireAuthorization("Operator")')
    expect(stripComments(endpoints)).toContain('RequestSizeLimitAttribute')
    expect(stripComments(endpoints)).not.toContain('EtlImportService')

    const jobService = read('../backend/src/SakuraFilter.Api/Services/OemImportJobService.cs')
    const jobServiceCode = stripComments(jobService)
    expect(jobServiceCode).not.toContain('EtlImportService')
    expect(jobServiceCode).toContain('StagingImportService')
    expect(jobServiceCode).toContain('StagingCleanService')
    expect(jobServiceCode).toContain('OemCatalogPublishService')
    // 执行顺序必须是 暂存导入 -> 清洗 -> 发布目录
    expect(jobServiceCode.indexOf('StagingImportService')).toBeLessThan(jobServiceCode.indexOf('StagingCleanService'))
    expect(jobServiceCode.indexOf('StagingCleanService')).toBeLessThan(jobServiceCode.indexOf('OemCatalogPublishService'))

    const generator = read('../backend/src/SakuraFilter.Etl/Staging/OemImportTemplateGenerator.cs')
    expect(generator).toContain('"oem_no_1"')
    // applications 模板必须沿用旧客户数据的 name 列作为 machine_brand 契约
    expect(generator).toContain('"name"')

    const card = stripComments(read('src/components/OemCatalogImportCard.vue'))
    expect(card).toContain('oemImportApi')
    expect(card).not.toMatch(/etlApi\.(?:upload|trigger)\s*\(/)
    expect(card).not.toContain('/admin/etl/trigger')
    expect(read('src/views/admin/AdminEtlView.vue')).toContain('<OemCatalogImportCard')

    const prodNginx = read('../docker/nginx.conf')
    expect(prodNginx).toContain('location = /api/admin/oem-import/upload')
    expect(prodNginx).toContain('client_max_body_size 110m')
  })

  it('ADR #70 阶段 E：正式发布同事务派生 public 投影，public 成为 catalog 派生投影', () => {
    const migration067 = read('../backend/migrations/067_catalog_public_projection_sync.sql')
    // 重写的发布函数必须保留锚点收敛与 catalog 三表写入，并追加 public 投影同步段
    expect(migration067).toContain('CREATE OR REPLACE FUNCTION catalog.publish_oem_clean_batch')
    expect(migration067).toContain('ON CONFLICT (oem_key) DO UPDATE')
    expect(migration067).toContain('ADR #70')
    expect(migration067).toContain('INSERT INTO public.products')
    expect(migration067).toContain('INSERT INTO public.cross_references')
    expect(migration067).toContain('INSERT INTO public.machine_applications')
    expect(migration067).toContain('DELETE FROM public.cross_references')
    expect(migration067).toContain('DELETE FROM public.machine_applications')
    // 投影必须带 catalog_product_id 回指，并按 chk_mr_1_format 过滤 mr_1
    expect(migration067).toContain('catalog_product_id')
    expect(migration067).toContain('^[A-Za-z0-9_-]{1,50}$')
    // 分类派生同步 public.type（显式 type 覆盖优先）
    expect(migration067).toContain('CREATE OR REPLACE FUNCTION catalog.refresh_product_families')
    expect(migration067).toContain('UPDATE public.products lp')
    // 正式导入任务依赖发布后刷新分类（与 067 配套）
    const publishService = read('../backend/src/SakuraFilter.Etl/Staging/OemCatalogPublishService.cs')
    expect(publishService).toContain('catalog.publish_oem_clean_batch')
    expect(publishService).toContain('catalog.refresh_product_families')
    // 文档同步：契约与边界文档必须声明阶段 E 口径
    expect(read('../docs/api-contract.md')).toContain('阶段 E（ADR #70）')
    expect(read('../docs/legacy-etl-boundary.md')).toContain('阶段 E：正式发布派生 public 投影')
  })

  it('ADR #71 阶段 F：legacy JSONL ETL / SSE / 广播器退役，仅保留 Meili 重建与孤儿机型端点', () => {
    const repoFile = (relative: string) => path.resolve(__dirname, '../..', relative)
    const stripComments = (source: string) => source.replace(/\/\*[\s\S]*?\*\//g, '').replace(/(^|[^:])\/\/.*$/gm, '$1')

    // 1) 旧实现文件物理删除
    for (const removed of [
      '../backend/src/SakuraFilter.Etl/EtlImportService.cs',
      '../backend/src/SakuraFilter.Etl/EtlTemplateGenerator.cs',
      '../backend/src/SakuraFilter.Etl/EtlSpreadsheetAdapter.cs',
      '../backend/src/SakuraFilter.Etl/EtlEntityDetector.cs',
      '../backend/src/SakuraFilter.Etl/IEtlProgressBroadcaster.cs',
      '../backend/src/SakuraFilter.Api/Services/EtlProgressBroadcaster.cs',
      '../backend/src/SakuraFilter.Api/Endpoints/EtlEndpoints.cs',
      '../backend/src/SakuraFilter.Api/Endpoints/AdminEtlEndpoints.cs',
      'src/composables/useEtlProgress.ts',
      'src/components/EtlPipeline.vue',
      'src/components/EtlKpiCards.vue',
      'src/components/EtlReasonCodePie.vue',
    ]) {
      expect(fs.existsSync(repoFile(removed)), `${removed} 应已随 ADR #71 删除`).toBe(false)
    }

    // 2) 后端：重建服务与精简端点
    const reindexService = read('../backend/src/SakuraFilter.Etl/MeiliReindexService.cs')
    expect(reindexService).toContain('public async Task<ReindexResult> ReindexAllAsync')
    expect(reindexService).toContain('public async Task<ReindexResult> ReindexFromIdAsync')
    expect(reindexService).toContain('EtlLockKeys.Global')
    expect(reindexService).toContain('GetStatus()')

    const meiliEndpoints = read('../backend/src/SakuraFilter.Api/Endpoints/AdminMeiliEndpoints.cs')
    // WHY stripComments: 文件头注释会说明“导入/上传/触发/进度/历史端点已下线”，
    //   守卫只能约束真实路由代码，注释里提到旧路径不等于暴露端点。
    const meiliCode = stripComments(meiliEndpoints)
    for (const keep of ['/api/admin/etl', '"/reindex-all"', '"/reindex-resume"', '"/reindex/status"', '.RequireRateLimiting("etl")', '.RequireAuthorization("Operator")', '.RequireAuthorization("ReadOnly")']) {
      expect(meiliCode).toContain(keep)
    }
    for (const gone of ['/trigger', '/upload', '/template', '/task', '/pause', '/resume', '/progress', '/history', 'progress/stream']) {
      expect(meiliCode, `AdminMeiliEndpoints 不得再暴露 ${gone}`).not.toContain(gone)
    }
    expect(meiliCode).not.toContain('EtlImportService')

    const appsEndpoints = read('../backend/src/SakuraFilter.Api/Endpoints/AdminAppsEndpoints.cs')
    expect(appsEndpoints).toContain('/api/admin/apps/orphans')
    expect(appsEndpoints).toContain('/api/admin/apps/orphan/{id}/link')
    expect(appsEndpoints).toContain('.RequireAuthorization("ReadOnly")')
    expect(appsEndpoints).toContain('.RequireAuthorization("Operator")')

    const routes = read('../backend/src/SakuraFilter.Api/Extensions/EndpointRouteBuilderExtensions.cs')
    expect(routes).not.toContain('MapEtlEndpoints')
    expect(routes).not.toContain('MapAdminEtlEndpoints')
    expect(routes).toContain('MapAdminMeiliEndpoints')
    expect(routes).toContain('MapAdminAppsEndpoints')

    const servicesCode = stripComments(read('../backend/src/SakuraFilter.Api/Extensions/ServiceCollectionExtensions.cs'))
    expect(servicesCode).toContain('new MeiliReindexService(')
    expect(servicesCode).not.toContain('new EtlImportService(')
    expect(servicesCode).not.toContain('EtlProgressBroadcaster')
    expect(read('../backend/src/SakuraFilter.Api/Program.cs')).not.toContain('InitEtlBroadcaster')
    expect(read('../backend/src/SakuraFilter.Api/appsettings.json')).not.toContain('"/api/etl"')
    expect(read('../backend/src/SakuraFilter.Api/Services/BusinessMetrics.cs')).toContain('MeiliReindexService')

    // 3) 前端：etlApi 仅保留重建入口，页面只保留正式导入 + 重建 + 告警状态
    const etlApiBlock = api.slice(api.indexOf('export const etlApi = {'), api.indexOf('// ===== 正式 OEM 目录导入'))
    expect(etlApiBlock).toContain("http.post('/admin/etl/reindex-all'")
    expect(etlApiBlock).toContain("http.get('/admin/etl/reindex/status'")
    for (const gone of ['template(', 'upload(', 'trigger(', 'cancel(', 'pause(', 'resume(', 'progress(', 'legacyStatus(', 'history(', 'reasonCodeAggregate(']) {
      expect(etlApiBlock, `etlApi 不得再暴露 ${gone}`).not.toContain(gone)
    }
    const etlView = read('src/views/admin/AdminEtlView.vue')
    expect(etlView).toContain('<OemCatalogImportCard')
    expect(etlView).toContain('etlApi.reindexStatus')
    expect(etlView).toContain('etlApi.reindexAll')
    for (const gone of ['etl-trigger-btn', 'etl-pause-btn', 'etl-cancel-btn', 'etl-resume-btn', 'useEtlProgress', 'form.jsonlPath', 'el-upload', 'lastDryRun']) {
      expect(etlView, `AdminEtlView 不得再包含旧控件/字段 ${gone}`).not.toContain(gone)
    }

    // 4) 文档：契约与边界文档声明阶段 F 口径
    expect(read('../docs/api-contract.md')).toContain('阶段 F（ADR #71）')
    expect(read('../docs/legacy-etl-boundary.md')).toContain('阶段 F：legacy JSONL ETL 正式退役')
    expect(read('../.ai/decisions.md')).toContain('#71 阶段 F')
  })
})
