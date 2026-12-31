import { beforeEach, describe, expect, it, vi } from 'vitest'

import { completeMfaReset } from '@/client/generated'
import { errorMessages } from '@/lib/form/errorMessages'
import { redirect } from '@/test-utils/nextNavigation'

import { createInvalidMfaResetLinkHref } from './invalid-link/navigation'
import { resetMfaAction } from './resetMfaAction'
import { createResetMfaSuccessHref } from './success/navigation'

const apiClient = vi.hoisted(() => ({ name: 'api-client' }))

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))
vi.mock('@/client/generated', () => ({ completeMfaReset: vi.fn() }))
vi.mock('@/client/server-api', () => ({ createPublicServerApiClient: () => apiClient }))

const values = { token: 'test-token', password: 'Passw0rd!' }

const givenApiResult = (result: { error?: unknown; response?: Response }) =>
  vi
    .mocked(completeMfaReset)
    .mockResolvedValue(result as unknown as Awaited<ReturnType<typeof completeMfaReset>>)

const run = (overrides: Partial<typeof values> = {}) => {
  const formData = new FormData()
  for (const [name, value] of Object.entries({ ...values, ...overrides })) {
    formData.set(name, value)
  }
  return resetMfaAction(undefined, formData)
}

beforeEach(() => {
  vi.mocked(completeMfaReset).mockReset()
})

describe('resetMfaAction', () => {
  it('resets MFA, then redirects to the success page', async () => {
    givenApiResult({ response: new Response() })

    await expect(run()).rejects.toThrow('NEXT_REDIRECT')

    expect(completeMfaReset).toHaveBeenCalledExactlyOnceWith({ client: apiClient, body: values })
    expect(redirect).toHaveBeenCalledExactlyOnceWith(createResetMfaSuccessHref())
  })

  it('redirects to the invalid link page when the link cannot be used', async () => {
    givenApiResult({ error: { status: 410 }, response: new Response(null, { status: 410 }) })

    await expect(run()).rejects.toThrow('NEXT_REDIRECT')

    expect(redirect).toHaveBeenCalledExactlyOnceWith(createInvalidMfaResetLinkHref())
  })

  it('puts an incorrect password error on its field', async () => {
    const message = 'The password is incorrect'
    givenApiResult({
      error: { errors: { Password: [message] } },
      response: new Response(null, { status: 400 }),
    })

    await expect(run()).resolves.toEqual({
      errorMap: { onServer: { fields: { password: [message] } } },
      errors: [],
    })
    expect(redirect).not.toHaveBeenCalled()
  })

  it.each([
    ['rate limited', 429, errorMessages.tooManyMfaResetAttempts],
    ['failed', 500, errorMessages.genericWithRetry],
  ])('returns a form-level error when the request is %s', async (_, status, message) => {
    givenApiResult({ error: { status }, response: new Response(null, { status }) })

    await expect(run()).resolves.toMatchObject({ errors: [message] })
    expect(redirect).not.toHaveBeenCalled()
  })

  it('returns a form-level error when the backend is unreachable', async () => {
    givenApiResult({ error: new Error('network') })

    await expect(run()).resolves.toMatchObject({ errors: [errorMessages.genericWithRetry] })
  })

  it('returns field errors without calling the API when the values are invalid', async () => {
    const state = await run({ password: ' ' })

    expect(state).toMatchObject({
      errorMap: {
        onServer: {
          fields: {
            password: [{ message: errorMessages.passwordRequired }],
          },
        },
      },
      errors: [],
    })
    expect(completeMfaReset).not.toHaveBeenCalled()
  })

  it.each([
    ['the password is incorrect', 400, { errors: { Password: ['Incorrect'] } }],
    ['the request is rate limited', 429, { status: 429 }],
    ['the request fails', 500, { status: 500 }],
  ])('never returns the password when %s', async (_, status, error) => {
    givenApiResult({ error, response: new Response(null, { status }) })

    expect(JSON.stringify(await run())).not.toContain(values.password)
  })

  it('rethrows unexpected errors', async () => {
    const failure = new Error('boom')
    vi.mocked(completeMfaReset).mockRejectedValue(failure)

    await expect(run()).rejects.toBe(failure)
  })
})
