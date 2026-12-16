import { beforeEach, describe, expect, it, vi } from 'vitest'

import { getConfirmIdentityPageHref } from '@/app/portal/confirm-identity/navigation'
import { initiateUpdateSmsMultiFactorAuthentication } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { clearStepUpToken, getStepUpToken } from '@/lib/auth/step-up/stepUpToken'
import { redirect, RedirectType } from '@/test-utils/nextNavigation'

import { smsMfaFlowPaths, type SmsMfaFlow } from './flows'
import { startSmsMfaUpdateAction } from './startSmsMfaUpdateAction'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))
vi.mock('@/client/generated', () => ({ initiateUpdateSmsMultiFactorAuthentication: vi.fn() }))
vi.mock('@/client/server-api', () => ({ createServerApiClient: vi.fn() }))
vi.mock('@/lib/auth/step-up/stepUpToken', () => ({
  clearStepUpToken: vi.fn(),
  getStepUpToken: vi.fn(),
}))

type InitiateResult = Awaited<ReturnType<typeof initiateUpdateSmsMultiFactorAuthentication>>

const client = {} as Awaited<ReturnType<typeof createServerApiClient>>
const phoneNumber = '07123456789'
const flows: SmsMfaFlow[] = ['update', 'add']

const mockInitiate = (result: Partial<InitiateResult>) =>
  vi.mocked(initiateUpdateSmsMultiFactorAuthentication).mockResolvedValue(result as InitiateResult)

beforeEach(() => {
  vi.mocked(createServerApiClient).mockResolvedValue(client)
  vi.mocked(getStepUpToken).mockResolvedValue('token')
  mockInitiate({ response: new Response() })
})

describe.each(flows)('startSmsMfaUpdateAction for %s', (flow) => {
  const { enterPhoneNumber: path, checkYourPhone } = smsMfaFlowPaths[flow]
  const expiredHref = getConfirmIdentityPageHref({ returnTo: path, reason: 'expired' })

  it('sends the code, clears the token and moves on', async () => {
    await expect(startSmsMfaUpdateAction({ flow, phoneNumber })).rejects.toThrow()

    expect(initiateUpdateSmsMultiFactorAuthentication).toHaveBeenCalledExactlyOnceWith({
      client,
      body: { phoneNumber },
      headers: { 'X-Step-Up-Token': 'token' },
    })
    expect(clearStepUpToken).toHaveBeenCalledExactlyOnceWith({ path })
    expect(redirect).toHaveBeenCalledExactlyOnceWith(checkYourPhone, RedirectType.replace)
  })

  it('asks the user to confirm their identity again when the token has gone', async () => {
    vi.mocked(getStepUpToken).mockResolvedValue(undefined)

    await expect(startSmsMfaUpdateAction({ flow, phoneNumber })).rejects.toThrow()

    expect(initiateUpdateSmsMultiFactorAuthentication).not.toHaveBeenCalled()
    expect(redirect).toHaveBeenCalledExactlyOnceWith(expiredHref, RedirectType.replace)
  })

  it('drops a rejected token and asks the user to confirm their identity again', async () => {
    mockInitiate({
      error: { status: 403, type: 'urn:ukps:problem:reauthentication-required' },
      response: new Response(null, { status: 403 }),
    })

    await expect(startSmsMfaUpdateAction({ flow, phoneNumber })).rejects.toThrow()

    expect(clearStepUpToken).toHaveBeenCalledExactlyOnceWith({ path })
    expect(redirect).toHaveBeenCalledExactlyOnceWith(expiredHref, RedirectType.replace)
  })
})

describe('startSmsMfaUpdateAction errors', () => {
  it.each([
    ['a 400', new Response(null, { status: 400 }), 'invalidPhoneNumber'],
    ['a 429', new Response(null, { status: 429 }), 'tooManyRequests'],
    ['another 403', new Response(null, { status: 403 }), 'error'],
    ['a 500', new Response(null, { status: 500 }), 'error'],
    ['no response', undefined, 'error'],
  ])('keeps the cookie on %s', async (_, response, status) => {
    mockInitiate({ error: {}, response })

    expect(await startSmsMfaUpdateAction({ flow: 'update', phoneNumber })).toEqual({ status })
    expect(clearStepUpToken).not.toHaveBeenCalled()
    expect(redirect).not.toHaveBeenCalled()
  })

  it('rejects invalid arguments before calling the backend', async () => {
    expect(await startSmsMfaUpdateAction({ flow: 'update', phoneNumber: ' ' })).toEqual({
      status: 'error',
    })
    expect(initiateUpdateSmsMultiFactorAuthentication).not.toHaveBeenCalled()
  })
})
