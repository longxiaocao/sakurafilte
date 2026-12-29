import type { APIRequestContext } from '@playwright/test'
import { execFileSync } from 'node:child_process'
import { getIsolatedPostgresCleanupTarget } from './isolated-env'

function requireIsolatedEnvironment(): void {
  if (process.env.TEST_ENV !== 'isolated' || process.env.E2E_MUTATION_TESTS !== '1') {
    throw new Error('临时 E2E 产品仅允许在显式隔离测试环境中创建或删除。')
  }
}

/**
 * 为隔离 E2E 创建短生命周期、可命中公开搜索的临时产品。
 * ADR #64 阶段 B：创建走正式目录端点 /api/admin/oem-catalog/products（同事务同步 public 投影与搜索待同步队列）。
 */
export async function createTemporaryProduct(
  request: APIRequestContext,
  token: string,
  purpose: string
): Promise<{ id: number; oemNo1: string }> {
  requireIsolatedEnvironment()
  const runId = `${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 8)}`.toUpperCase()
  const oemNo1 = `E2E-${purpose}-${runId}`
  // 公开搜索只会索引带已发布 OEM3 交叉引用的产品；MR.1 仍按业务约定保持为空。
  const oemBrand = `E2E-${purpose.toUpperCase()}-${runId}`
  const oemNo3 = `E2E-OEM3-${runId}`
  const response = await request.post(`${process.env.BACKEND_URL}/api/admin/oem-catalog/products`, {
    headers: { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' },
    data: {
      oemNo1,
      mr1: null,
      productName1: `E2E filter ${purpose} ${runId}`,
      productName2: `E2E filter fixture ${runId}`,
      isPublished: true,
      crossReferences: [{
        productName1: `E2E filter ${purpose} ${runId}`,
        oemBrand,
        oemNo3,
        oem2: null,
        sortOrder: 0,
        machineType: 'others',
        isPublished: true
      }],
      machineApplications: []
    },
    timeout: 20000
  })
  if (!response.ok()) {
    throw new Error(`创建隔离 E2E 临时产品失败: ${response.status()} ${await response.text()}`)
  }
  const product = await response.json()
  return { id: product.id as number, oemNo1: (product.oemNoDisplay || oemNo1) as string }
}

/** 单引号 SQL 字符串字面量，转义内嵌单引号并拒绝 NUL。 */
export function sqlStringLiteral(value: string): string {
  if (value.includes('\u0000')) throw new Error('SQL 字符串不能包含 NUL 字符')
  return `'${value.replace(/'/g, "''")}'`
}

/**
 * 生成临时产品清理 SQL：同时删除 catalog 正式层与 public 兼容投影（含外键级联）并清理搜索待同步队列。
 * 目录当前没有删除接口，隔离夹具清理只能直连隔离 PG；oem 值经 SQL 字符串字面量转义，避免拼接注入。
 */
export function buildTemporaryProductCleanupSql(oemNo1: string): string {
  const oem = sqlStringLiteral(oemNo1)
  return `
WITH target AS (
  SELECT id, oem_no_1_display
  FROM catalog.oem_products
  WHERE oem_no_1_normalized = catalog.normalize_oem_no1(${oem})
),
legacy AS (
  SELECT p.id
  FROM public.products p
  JOIN target t
    ON p.oem_no_display = t.oem_no_1_display
    OR regexp_replace(upper(p.oem_no_display), '\\s+', '', 'g') = catalog.normalize_oem_no1(t.oem_no_1_display)
    OR regexp_replace(upper(coalesce(p.oem_no_normalized, '')), '\\s+', '', 'g') = catalog.normalize_oem_no1(t.oem_no_1_display)
),
clear_pending AS (
  DELETE FROM public.search_index_pending
  WHERE payload->>'product_id' IN (SELECT id::text FROM legacy)
  RETURNING 1
),
enqueue_meili_delete AS (
  INSERT INTO public.search_index_pending (operation, payload, retry_count, created_at, next_retry_at)
  SELECT 'delete', jsonb_build_array(id::text), 0, now(), now()
  FROM legacy
  WHERE NOT EXISTS (
    SELECT 1 FROM public.search_index_pending p
    WHERE p.operation = 'delete' AND p.payload = jsonb_build_array(legacy.id::text)
  )
  RETURNING 1
),
delete_legacy AS (
  DELETE FROM public.products WHERE id IN (SELECT id FROM legacy)
  RETURNING 1
)
DELETE FROM catalog.oem_products
WHERE oem_no_1_normalized = catalog.normalize_oem_no1(:'oem');
`
}

type ExecFileSyncLike = typeof execFileSync

/**
 * 清理隔离 E2E 临时产品。
 * 依赖隔离环境显式声明的 PG_CONTAINER/PG_DB，拒绝生产容器或正式数据库。
 */
export async function deleteTemporaryProduct(
  oemNo1: string,
  env: NodeJS.ProcessEnv = process.env,
  exec: ExecFileSyncLike = execFileSync
): Promise<void> {
  requireIsolatedEnvironment()
  const target = getIsolatedPostgresCleanupTarget(env)
  const args = [
    'exec', '-i', target.container,
    'psql', '-v', 'ON_ERROR_STOP=1',
    '-U', target.user,
    '-d', target.database,
    '-c', buildTemporaryProductCleanupSql(oemNo1)
  ]
  try {
    exec('docker', args, { encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe'] })
  } catch (error) {
    const reason = error instanceof Error ? error.message : String(error)
    throw new Error(`清理隔离 E2E 临时产品失败: ${reason}`)
  }
}
