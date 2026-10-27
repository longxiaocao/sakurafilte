import type { APIRequestContext } from '@playwright/test'

function requireIsolatedEnvironment(): void {
  if (process.env.TEST_ENV !== 'isolated' || process.env.E2E_MUTATION_TESTS !== '1') {
    throw new Error('临时 E2E 产品仅允许在显式隔离测试环境中创建或删除。')
  }
}

/** 为隔离 E2E 创建短生命周期、可命中公开搜索的临时产品。 */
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
  const response = await request.post(`${process.env.BACKEND_URL}/api/admin/products/`, {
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

/** 通过后台软删除端点清理隔离 E2E 临时产品。 */
export async function deleteTemporaryProduct(
  request: APIRequestContext,
  token: string,
  id: number
): Promise<void> {
  requireIsolatedEnvironment()
  const response = await request.delete(`${process.env.BACKEND_URL}/api/admin/products/${id}`, {
    headers: { Authorization: `Bearer ${token}` },
    timeout: 15000
  })
  if (!response.ok()) {
    throw new Error(`软删除隔离 E2E 临时产品失败: ${response.status()} ${await response.text()}`)
  }
}
