import { expect } from '@playwright/test'

/**
 * 写入型专项 E2E 的环境闸门。
 * WHY: 鉴权、ETL、排序、乐观锁和故障注入都会改变服务状态，不能因为
 *      BASE_URL 指向 localhost 就误认为它是测试环境。
 */
export function requireIsolatedMutationEnv(scope: string): void {
  const testEnv = process.env.TEST_ENV
  const mutationEnabled = process.env.E2E_MUTATION_TESTS
  const backend = process.env.BACKEND_URL
  const frontend = process.env.BASE_URL

  if (testEnv !== 'isolated' || mutationEnabled !== '1') {
    throw new Error(
      `[${scope}] 已阻止写入型专项测试：必须显式设置 TEST_ENV=isolated E2E_MUTATION_TESTS=1，` +
        '并使用独立数据库/服务。禁止直接对生产环境执行。'
    )
  }

  if (!backend || !frontend) {
    throw new Error(
      `[${scope}] 已阻止写入型专项测试：必须显式提供 BACKEND_URL 和 BASE_URL，不能使用默认地址。`
    )
  }

  const productionMarkers = [/sakura-prod/i, /production/i, /\.prod\./i]
  if ([backend, frontend].some((url) => productionMarkers.some((marker) => marker.test(url)))) {
    throw new Error(`[${scope}] 已阻止写入型专项测试：目标地址看起来属于生产环境。`)
  }

  if (process.env.PG_TEST_CONNECTION_STRING) {
    const connection = process.env.PG_TEST_CONNECTION_STRING.toLowerCase()
    expect(connection).toMatch(/database=|dbname=/)
    expect(connection).not.toMatch(/database=(sakurafilter|production)(?:[;\s]|$)/)
  }
}

/** Meili 停止/恢复测试必须显式指定隔离容器，避免误停生产实例。 */
export function requireIsolatedMeiliContainer(scope: string): string {
  requireIsolatedMutationEnv(scope)
  const container = process.env.MEILI_CONTAINER
  if (!container || container === 'sakura-meili' || container === 'meilisearch') {
    throw new Error(
      `[${scope}] 已阻止故障注入：必须通过 MEILI_CONTAINER 指定独立测试 Meilisearch 容器。`
    )
  }
  return container
}
