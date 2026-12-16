import { beforeEach, describe, expect, it, vi } from 'vitest'

import { resendVerificationEmail } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'

import { resendWorkEmailVerification } from './actions' // adjust to your file name

class RedirectError extends Error {
  constructor(
    public url: string,
    public type?: string,
  ) {
    super('NEXT_REDIRECT')
  }
}

vi.mock('next/navigation', () => ({
  RedirectType: { push: 'push', replace: 'replace' },
  redirect: vi.fn((url: string, type?: string) => {
    throw new RedirectError(url, type)
  }),
  // Mirror the real behaviour: framework errors are rethrown, others are swallowed
  unstable_rethrow: vi.fn((error: unknown) => {
    if (error instanceof RedirectError || (error as Error)?.message === 'DYNAMIC_SERVER_USAGE') {
      throw error
    }
  }),
}))

vi.mock('@/client/generated', () => ({ resendVerificationEmail: vi.fn() }))
vi.mock('@/client/server-api', () => ({ createServerApiClient: vi.fn() }))
const editEmailPath = '/portal/organisations/7/users/42/details/edit-details/email'
const onSuccess = `${editEmailPath}?verificationLinkResent=true`
const onError = `${editEmailPath}?error=true`

const run = () => resendWorkEmailVerification(7, 42, undefined, new FormData())

describe('resendWorkEmailVerification', () => {
  const client = { name: 'api-client' }

  beforeEach(() => {
    vi.clearAllMocks()
    vi.mocked(createServerApiClient).mockResolvedValue(client as never)
  })

  it('calls the API with the user id and server client', async () => {
    vi.mocked(resendVerificationEmail).mockResolvedValue({ response: { ok: true } } as never)

    await expect(run()).rejects.toBeInstanceOf(RedirectError)

    expect(resendVerificationEmail).toHaveBeenCalledWith({ path: { userId: 42 }, client })
  })

  it('redirects back to the edit email page with verificationLinkResent when the request succeeds', async () => {
    vi.mocked(resendVerificationEmail).mockResolvedValue({ response: { ok: true } } as never)

    await expect(run()).rejects.toMatchObject({ url: onSuccess, type: 'replace' })
  })

  it('redirects back to the edit email page with an error when the response is not ok', async () => {
    vi.mocked(resendVerificationEmail).mockResolvedValue({
      response: { ok: false },
      error: { message: 'nope' },
    } as never)

    await expect(run()).rejects.toMatchObject({ url: onError, type: 'replace' })
  })

  it('redirects back to the edit email page with an error when the API call throws', async () => {
    vi.mocked(resendVerificationEmail).mockRejectedValue(new Error('network down'))

    await expect(run()).rejects.toMatchObject({ url: onError, type: 'replace' })
  })

  it('rethrows framework errors instead of redirecting to the error page', async () => {
    const frameworkError = new Error('DYNAMIC_SERVER_USAGE')
    vi.mocked(createServerApiClient).mockRejectedValue(frameworkError)

    await expect(run()).rejects.toBe(frameworkError)
  })

  it.each([
    ['a non-integer organisation id', 7.5, 42],
    ['a non-positive user id', 7, 0],
    ['a string user id', 7, '42'],
  ])('throws without calling the API for %s', async (_, orgId, uId) => {
    await expect(
      resendWorkEmailVerification(orgId, uId, undefined, new FormData()),
    ).rejects.toThrow('Invalid resend verification email arguments')

    expect(resendVerificationEmail).not.toHaveBeenCalled()
  })
})
