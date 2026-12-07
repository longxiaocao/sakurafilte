import { execFileSync } from 'node:child_process'

interface BackendContainerInspection {
  Config?: { Env?: string[] }
  NetworkSettings?: {
    Ports?: Record<string, Array<{ HostIp?: string; HostPort?: string }> | null>
    Networks?: Record<string, { Aliases?: string[] }>
  }
}

type InspectBackendContainer = (containerId: string) => BackendContainerInspection

function inspectDockerContainer(containerId: string): BackendContainerInspection {
  try {
    const output = execFileSync('docker', ['inspect', containerId], {
      encoding: 'utf8',
      stdio: ['ignore', 'pipe', 'pipe']
    })
    const containers = JSON.parse(output) as BackendContainerInspection[]
    if (!containers[0]) throw new Error('docker inspect 没有返回容器')
    return containers[0]
  } catch (error) {
    const reason = error instanceof Error ? error.message : String(error)
    throw new Error(`无法检查隔离 API 容器 ${containerId}：${reason}`)
  }
}

function getConnectionParameter(connectionString: string, parameter: string): string | undefined {
  const match = connectionString.match(new RegExp(`(?:^|;)\\s*(?:${parameter})\\s*=\\s*(?:"([^"]*)"|'([^']*)'|([^;]*))`, 'i'))
  return (match?.[1] ?? match?.[2] ?? match?.[3])?.trim()
}

function getDatabaseName(connectionString: string): string | undefined {
  return getConnectionParameter(connectionString, 'database|initial catalog')
}

function isLoopback(hostname: string): boolean {
  const host = hostname.toLowerCase().replace(/^\[|\]$/g, '')
  return host === 'localhost' || host === '127.0.0.1' || host === '::1'
}

/**
 * 写入型专项 E2E 的环境闸门。
 * WHY: 鉴权、ETL、排序、乐观锁和故障注入都会改变服务状态，不能因为
 *      BASE_URL 指向 localhost 就误认为它是测试环境。
 */
export function requireIsolatedMutationEnv(
  scope: string,
  env: NodeJS.ProcessEnv = process.env,
  inspectContainer: InspectBackendContainer = inspectDockerContainer
): void {
  const testEnv = env.TEST_ENV
  const mutationEnabled = env.E2E_MUTATION_TESTS
  const backend = env.BACKEND_URL
  const frontend = env.BASE_URL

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

  let backendUrl: URL
  let frontendUrl: URL
  try {
    backendUrl = new URL(backend)
    frontendUrl = new URL(frontend)
  } catch {
    throw new Error(`[${scope}] BACKEND_URL 和 BASE_URL 必须是有效的绝对 URL。`)
  }
  if (![backendUrl, frontendUrl].every((url) => ['http:', 'https:'].includes(url.protocol) && isLoopback(url.hostname))) {
    throw new Error(`[${scope}] 写入型专项测试只允许通过 loopback 访问隔离前后端。`)
  }

  const productionMarkers = [/sakura-prod/i, /production/i, /\.prod\./i]
  if ([backend, frontend].some((url) => productionMarkers.some((marker) => marker.test(url)))) {
    throw new Error(`[${scope}] 已阻止写入型专项测试：目标地址看起来属于生产环境。`)
  }

  const pgConnection = env.PG_TEST_CONNECTION_STRING?.trim()
  const pgDatabase = pgConnection ? getDatabaseName(pgConnection) : undefined
  const pgHost = pgConnection ? getConnectionParameter(pgConnection, 'host|server') : undefined
  const pgPort = pgConnection ? getConnectionParameter(pgConnection, 'port') ?? '5432' : undefined
  const declaredDatabase = env.PG_DB?.trim()
  const backendContainer = env.BACKEND_CONTAINER?.trim()
  const postgresContainer = env.PG_CONTAINER?.trim()
  if (!pgConnection || !pgDatabase || !pgHost || !declaredDatabase) {
    throw new Error(`[${scope}] 已阻止写入型专项测试：必须显式提供 PG_TEST_CONNECTION_STRING 和 PG_DB。`)
  }
  if (/^(sakurafilter|production)$/i.test(pgDatabase) || /prod/i.test(pgDatabase)) {
    throw new Error(`[${scope}] 已阻止写入型专项测试：PG_TEST_CONNECTION_STRING 指向正式或疑似生产数据库。`)
  }
  if (pgDatabase.toLowerCase() !== declaredDatabase.toLowerCase()) {
    throw new Error(`[${scope}] PG_DB 与 PG_TEST_CONNECTION_STRING 中的数据库名不一致。`)
  }
  if (!backendContainer) {
    throw new Error(`[${scope}] 已阻止写入型专项测试：必须通过 BACKEND_CONTAINER 指定待验证的 API 容器。`)
  }
  if (!postgresContainer) {
    throw new Error(`[${scope}] 已阻止写入型专项测试：必须通过 PG_CONTAINER 指定测试 PostgreSQL 容器。`)
  }

  const inspection = inspectContainer(backendContainer)
  const connectionEnv = inspection.Config?.Env?.find((entry) => entry.toLowerCase().startsWith('connectionstrings__postgres='))
  const backendConnection = connectionEnv?.slice(connectionEnv.indexOf('=') + 1)
  const backendDatabase = backendConnection ? getDatabaseName(backendConnection) : undefined
  if (!backendDatabase || backendDatabase.toLowerCase() !== pgDatabase.toLowerCase()) {
    throw new Error(`[${scope}] API 容器数据库与 PG_TEST_CONNECTION_STRING 不一致。`)
  }

  const port = backendUrl.port || (backendUrl.protocol === 'https:' ? '443' : '80')
  // WHY 候选/生产 Dockerfile.api 监听 8080，历史 E2E 镜像监听 5148；两者均为合法的容器内
  //   监听端口。按实际映射校验二者之一，避免端口迁移后写入型 E2E 被闸门误阻；安全检查强度不变。
  const publishedApiPorts = [
    ...(inspection.NetworkSettings?.Ports?.['8080/tcp'] ?? []),
    ...(inspection.NetworkSettings?.Ports?.['5148/tcp'] ?? [])
  ]
  const reachesInspectedContainer = publishedApiPorts.some((binding) =>
    binding.HostIp !== undefined && isLoopback(binding.HostIp) && binding.HostPort === port
  )
  if (!reachesInspectedContainer) {
    throw new Error(`[${scope}] BACKEND_URL 与隔离 API 容器端口映射不一致。`)
  }

  const postgresInspection = inspectContainer(postgresContainer)
  const postgresDatabaseEnv = postgresInspection.Config?.Env?.find((entry) => entry.toLowerCase().startsWith('postgres_db='))
  const postgresDatabase = postgresDatabaseEnv?.slice(postgresDatabaseEnv.indexOf('=') + 1)
  if (!postgresDatabase || postgresDatabase.toLowerCase() !== pgDatabase.toLowerCase()) {
    throw new Error(`[${scope}] PostgreSQL 容器数据库与 PG_TEST_CONNECTION_STRING 不一致。`)
  }

  const postgresPort = Number(pgPort)
  const pgPortBindings = postgresInspection.NetworkSettings?.Ports?.['5432/tcp'] ?? []
  const reachesInspectedPostgres = isLoopback(pgHost) && pgPortBindings.some((binding) =>
    binding.HostIp !== undefined && isLoopback(binding.HostIp) && Number(binding.HostPort) === postgresPort
  )
  if (!reachesInspectedPostgres) {
    throw new Error(`[${scope}] PG_TEST_CONNECTION_STRING 与隔离 PostgreSQL 容器端口映射不一致。`)
  }

  const backendDatabaseHost = getConnectionParameter(backendConnection, 'host|server')?.toLowerCase()
  const backendDatabasePort = Number(getConnectionParameter(backendConnection, 'port') ?? '5432')
  if (backendDatabasePort !== 5432) {
    throw new Error(`[${scope}] API 容器数据库端口不是指定隔离 PostgreSQL 容器的 5432 端口。`)
  }
  const backendNetworks = inspection.NetworkSettings?.Networks ?? {}
  const postgresNetworks = postgresInspection.NetworkSettings?.Networks ?? {}
  const sharesDatabaseNetwork = Object.entries(postgresNetworks).some(([network, details]) => {
    const backendAliases = backendNetworks[network]?.Aliases ?? []
    return backendAliases.length > 0
      && (details.Aliases ?? []).some((alias) => alias.toLowerCase() === backendDatabaseHost)
  })
  if (!sharesDatabaseNetwork) {
    throw new Error(`[${scope}] API 容器的数据库主机名未解析到指定 PG_CONTAINER 的共享 Docker 网络别名。`)
  }
}

export interface IsolatedPostgresCleanupTarget {
  container: string
  database: string
  user: string
}

/** 需要直连 PostgreSQL 清理 E2E 夹具时，只允许使用显式声明的隔离目标。 */
export function getIsolatedPostgresCleanupTarget(
  env: NodeJS.ProcessEnv = process.env
): IsolatedPostgresCleanupTarget {
  const container = env.PG_CONTAINER?.trim()
  const database = env.PG_DB?.trim()
  const user = env.PG_USER?.trim() || 'postgres'
  const safeIdentifier = /^[A-Za-z0-9_.-]+$/

  if (!container || !database) {
    throw new Error('写入型 E2E 必须明确指定 PG_CONTAINER 和 PG_DB，避免清理目标落到旧容器或未知数据库')
  }
  if (container.toLowerCase() === 'sakura-postgres' || database.toLowerCase() === 'sakurafilter') {
    throw new Error('拒绝正式数据库清理目标')
  }
  if (![container, database, user].every((value) => safeIdentifier.test(value))) {
    throw new Error('PG_CONTAINER、PG_DB 和 PG_USER 只能包含字母、数字、点、下划线或连字符')
  }

  return { container, database, user }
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
