import { describe, expect, it, vi } from 'vitest'
import { createTemporaryProduct, deleteTemporaryProduct } from '../../tests/e2e/helpers/temporary-product'

describe('隔离 E2E 临时产品夹具', () => {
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
      expect.stringMatching(/\/api\/admin\/products\/?$/),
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

  it('通过后台软删除 API 清理夹具产品', async () => {
    process.env.TEST_ENV = 'isolated'
    process.env.E2E_MUTATION_TESTS = '1'
    const deleteRequest = vi.fn().mockResolvedValue({ ok: () => true })
    await deleteTemporaryProduct({ delete: deleteRequest } as never, 'jwt', 42)

    expect(deleteRequest).toHaveBeenCalledWith(
      expect.stringMatching(/\/api\/admin\/products\/42$/),
      expect.objectContaining({ headers: { Authorization: 'Bearer jwt' } })
    )
  })
})
