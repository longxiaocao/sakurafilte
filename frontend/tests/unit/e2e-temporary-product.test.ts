import { describe, expect, it, vi } from 'vitest'
import { buildTemporaryProductCleanupSql, createTemporaryProduct, deleteTemporaryProduct, sqlStringLiteral } from '../../tests/e2e/helpers/temporary-product'
import { getIsolatedPostgresCleanupTarget, requireIsolatedMutationEnv } from '../../tests/e2e/helpers/isolated-env'

describe('隔离 E2E 临时产品夹具', () => {
  const isolatedMutationEnv = {
    TEST_ENV: 'isolated',
    E2E_MUTATION_TESTS: '1',
    BASE_URL: 'http://localhost:58080',
    BACKEND_URL: 'http://localhost:55148',
    BACKEND_CONTAINER: 'sakurafilter-e2e-backend-1',
    PG_CONTAINER: 'sakurafilter-e2e-postgres-1',
    PG_TEST_CONNECTION_STRING: 'Host=localhost;Port=55432;Database=sakurafilter_e2e;Username=postgres;Password=test-only',
    PG_DB: 'sakurafilter_e2e'
  }

  const isolatedBackendInspection = {
    Config: {
      Env: ['ConnectionStrings__Postgres=Host=postgres;Port=5432;Database=sakurafilter_e2e;Username=postgres;Password=test-only']
    },
    NetworkSettings: {
      Ports: { '5148/tcp': [{ HostIp: '127.0.0.1', HostPort: '55148' }] },
      Networks: { 'sakurafilter-e2e_sakura-net': { Aliases: ['backend'] } }
    }
  }

  const isolatedPostgresInspection = {
    Config: { Env: ['POSTGRES_DB=sakurafilter_e2e'] },
    NetworkSettings: {
      Ports: { '5432/tcp': [{ HostIp: '127.0.0.1', HostPort: '55432' }] },
      Networks: { 'sakurafilter-e2e_sakura-net': { Aliases: ['postgres'] } }
    }
  }
  const inspectIsolatedContainers = (containerId: string) =>
    containerId === isolatedMutationEnv.BACKEND_CONTAINER ? isolatedBackendInspection : isolatedPostgresInspection

  it.skipIf(process.env.E2E_VALIDATE_DOCKER_ISOLATION !== '1')(
    '当前隔离 Compose 中 API、PostgreSQL 与 loopback 端口映射通过真实 docker inspect 复核',
    () => {
      // WHY: Vite/Vitest 将 BASE_URL 保留为应用 base（默认是 /），不能直接拿它当 E2E 前端地址。
      const env = {
        ...process.env,
        BASE_URL: process.env.E2E_FRONTEND_URL || process.env.BASE_URL
      }
      requireIsolatedMutationEnv('docker-isolation-smoke', env)
    }
  )

  it('缺少测试数据库连接串时拒绝运行写入型专项测试', () => {
    const env = { ...isolatedMutationEnv, PG_TEST_CONNECTION_STRING: '' }
    expect(() => requireIsolatedMutationEnv('test', env, inspectIsolatedContainers))
      .toThrow('必须显式提供 PG_TEST_CONNECTION_STRING')
  })

  it('API 容器实际数据库必须与测试连接串及声明的 PG_DB 一致', () => {
    const wrongBackend = {
      ...isolatedBackendInspection,
      Config: { Env: ['ConnectionStrings__Postgres=Host=postgres;Port=5432;Database=sakurafilter;Username=postgres'] }
    }
    expect(() => requireIsolatedMutationEnv('test', isolatedMutationEnv, (containerId) =>
      containerId === isolatedMutationEnv.BACKEND_CONTAINER ? wrongBackend : isolatedPostgresInspection))
      .toThrow('API 容器数据库与 PG_TEST_CONNECTION_STRING 不一致')
  })

  it('BACKEND_URL 必须指向已检查容器实际映射的 loopback 端口', () => {
    const env = { ...isolatedMutationEnv, BACKEND_URL: 'http://localhost:5148' }
    expect(() => requireIsolatedMutationEnv('test', env, inspectIsolatedContainers))
      .toThrow('BACKEND_URL 与隔离 API 容器端口映射不一致')
  })

  it('PostgreSQL 容器、网络别名和 PG 测试连接串必须指向同一隔离实例', () => {
    const wrongPostgres = {
      ...isolatedPostgresInspection,
      Config: { Env: ['POSTGRES_DB=sakurafilter'] }
    }
    expect(() => requireIsolatedMutationEnv('test', isolatedMutationEnv, (containerId) =>
      containerId === isolatedMutationEnv.BACKEND_CONTAINER ? isolatedBackendInspection : wrongPostgres))
      .toThrow('PostgreSQL 容器数据库与 PG_TEST_CONNECTION_STRING 不一致')
  })

  it('API 容器必须通过共享 Docker 网络别名连接指定 PostgreSQL 容器', () => {
    const backendOnAnotherNetwork = {
      ...isolatedBackendInspection,
      NetworkSettings: {
        ...isolatedBackendInspection.NetworkSettings,
        Networks: { 'unrelated-compose_default': { Aliases: ['backend'] } }
      }
    }
    expect(() => requireIsolatedMutationEnv('test', isolatedMutationEnv, (containerId) =>
      containerId === isolatedMutationEnv.BACKEND_CONTAINER ? backendOnAnotherNetwork : isolatedPostgresInspection))
      .toThrow('API 容器的数据库主机名未解析到指定 PG_CONTAINER 的共享 Docker 网络别名')
  })

  it('API 容器的 PostgreSQL 端口必须连接隔离数据库容器的 5432 端口', () => {
    const wrongDatabasePort = {
      ...isolatedBackendInspection,
      Config: {
        Env: ['ConnectionStrings__Postgres=Host=postgres;Port=6432;Database=sakurafilter_e2e;Username=postgres']
      }
    }
    expect(() => requireIsolatedMutationEnv('test', isolatedMutationEnv, (containerId) =>
      containerId === isolatedMutationEnv.BACKEND_CONTAINER ? wrongDatabasePort : isolatedPostgresInspection))
      .toThrow('API 容器数据库端口不是指定隔离 PostgreSQL 容器的 5432 端口')
  })

  it('隔离 API 容器、API 地址与测试数据库一致时允许继续', () => {
    expect(() => requireIsolatedMutationEnv('test', isolatedMutationEnv, inspectIsolatedContainers))
      .not.toThrow()
  })

  it('缺少明确的隔离 PostgreSQL 清理目标时拒绝继续', () => {
    expect(() => getIsolatedPostgresCleanupTarget({})).toThrow('必须明确指定 PG_CONTAINER 和 PG_DB')
  })

  it('只使用调用方明确指定的隔离 PostgreSQL 清理目标', () => {
    expect(getIsolatedPostgresCleanupTarget({ PG_CONTAINER: 'candidate-postgres', PG_DB: 'sakurafilter_e2e' }))
      .toEqual({ container: 'candidate-postgres', database: 'sakurafilter_e2e', user: 'postgres' })
  })

  it('拒绝将隔离清理目标指向正式数据库', () => {
    expect(() => getIsolatedPostgresCleanupTarget({ PG_CONTAINER: 'sakura-postgres', PG_DB: 'sakurafilter' }))
      .toThrow('拒绝正式数据库清理目标')
  })

  it('非隔离环境拒绝创建测试产品', async () => {
    const previousEnv = process.env.TEST_ENV
    const previousMutationFlag = process.env.E2E_MUTATION_TESTS
    delete process.env.TEST_ENV
    delete process.env.E2E_MUTATION_TESTS

    await expect(createTemporaryProduct({ post: vi.fn() } as never, 'jwt', 'search'))
      .rejects.toThrow('仅允许在显式隔离测试环境中')

    if (previousEnv === undefined) delete process.env.TEST_ENV
    else process.env.TEST_ENV = previousEnv
    if (previousMutationFlag === undefined) delete process.env.E2E_MUTATION_TESTS
    else process.env.E2E_MUTATION_TESTS = previousMutationFlag
  })

  it('创建可被公开搜索的已发布临时产品，并保持 MR.1 为空', async () => {
    process.env.TEST_ENV = 'isolated'
    process.env.E2E_MUTATION_TESTS = '1'
    const post = vi.fn().mockResolvedValue({
      ok: () => true,
      json: async () => ({ id: 42, oemNoDisplay: 'E2E-SEARCH-ABC' }),
      text: async () => ''
    })
    const result = await createTemporaryProduct({ post } as never, 'jwt', 'search')

    expect(result.id).toBe(42)
    expect(post).toHaveBeenCalledWith(
      expect.stringMatching(/\/api\/admin\/oem-catalog\/products$/),
      expect.objectContaining({
        headers: expect.objectContaining({ Authorization: 'Bearer jwt' }),
        data: expect.objectContaining({
          mr1: null,
          isPublished: true,
          productName1: expect.stringContaining('filter'),
          crossReferences: [expect.objectContaining({
            oemBrand: expect.stringMatching(/^E2E-/),
            oemNo3: expect.stringMatching(/^E2E-/),
            isPublished: true
          })],
          machineApplications: []
        })
      })
    )
  })

  it('清理 SQL 同时删除 catalog 正式层与 public 投影并清理搜索队列', () => {
    const sql = buildTemporaryProductCleanupSql('E2E-SEARCH-ABC')
    expect(sql).toContain('DELETE FROM catalog.oem_products')
    expect(sql).toContain('DELETE FROM public.products')
    expect(sql).toContain('public.search_index_pending')
    expect(sql).toContain("catalog.normalize_oem_no1('E2E-SEARCH-ABC')")
    expect(sql).toContain('jsonb_build_array(id::text)')
    expect(sqlStringLiteral("E2E-O'BRIEN")).toBe("'E2E-O''BRIEN'")
    expect(() => sqlStringLiteral('E2E\u0000')).toThrow('NUL')
  })

  it('通过隔离 PG 容器直连清理临时产品（不再调用旧写端点）', async () => {
    process.env.TEST_ENV = 'isolated'
    process.env.E2E_MUTATION_TESTS = '1'
    const exec = vi.fn()
    await deleteTemporaryProduct('E2E-SEARCH-ABC', { ...isolatedMutationEnv }, exec as never)

    expect(exec).toHaveBeenCalledTimes(1)
    const [command, args] = exec.mock.calls[0]
    expect(command).toBe('docker')
    expect(args).toEqual(expect.arrayContaining([
      'exec', '-i', 'sakurafilter-e2e-postgres-1',
      'psql', '-v', 'ON_ERROR_STOP=1',
      '-U', 'postgres',
      '-d', 'sakurafilter_e2e',
      '-c', expect.stringContaining("catalog.normalize_oem_no1('E2E-SEARCH-ABC')")
    ]))
  })

  it('拒绝把清理目标指向正式数据库', async () => {
    process.env.TEST_ENV = 'isolated'
    process.env.E2E_MUTATION_TESTS = '1'
    const exec = vi.fn()
    await expect(
      deleteTemporaryProduct('E2E-SEARCH-ABC', {
        ...isolatedMutationEnv,
        PG_CONTAINER: 'sakura-postgres',
        PG_DB: 'sakurafilter'
      }, exec as never)
    ).rejects.toThrow('拒绝正式数据库清理目标')
    expect(exec).not.toHaveBeenCalled()
  })
})
