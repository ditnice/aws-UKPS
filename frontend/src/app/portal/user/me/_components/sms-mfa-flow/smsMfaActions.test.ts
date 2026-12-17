import { beforeEach, describe, expect, it, vi } from 'vitest'

import { getConfirmIdentityPageHref } from '@/app/portal/confirm-identity/navigation'
import {
  initiateUpdateSmsMultiFactorAuthentication,
  verifyUpdateSmsMultiFactorAuthentication,
} from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { clearStepUpToken, getStepUpToken } from '@/lib/auth/step-up/stepUpToken'
import { redirect, RedirectType } from '@/test-utils/nextNavigation'

import { buildMyDetailsHref } from '../../navigation'

import { smsMfaFlowPaths } from './flows'
import { sendSmsMfaCode, verifySmsMfaCode } from './smsMfaActions'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))
vi.mock('@/client/generated', () => ({
  initiateUpdateSmsMultiFactorAuthentication: vi.fn(),
  verifyUpdateSmsMultiFactorAuthentication: vi.fn(),
}))
vi.mock('@/client/server-api', () => ({ createServerApiClient: vi.fn() }))
vi.mock('@/lib/auth/step-up/stepUpToken', () => ({
  clearStepUpToken: vi.fn(),
  getStepUpToken: vi.fn(),
}))

type InitiateResult = Awaited<ReturnType<typeof initiateUpdateSmsMultiFactorAuthentication>>
type VerifyResult = Awaited<ReturnType<typeof verifyUpdateSmsMultiFactorAuthentication>>

const client = {} as Awaited<ReturnType<typeof createServerApiClient>>
const headers = { 'X-Step-Up-Token': 'token' }
const reauthenticationRequired = {
  error: { status: 403, type: 'urn:ukps:problem:reauthentication-required' },
  response: { status: 403 },
}
const retained = (status: number) => ({
  error: { status, type: 'urn:ukps:problem:step-up-token-retained' },
  response: { status },
})
const unknownOutcomes = [
  ['no response', { error: new Error('fetch failed') }],
  ['a 500', { error: { status: 500 }, response: { status: 500 } }],
  [
    'a 403 that is not about reauthentication',
    { error: { status: 403 }, response: { status: 403 } },
  ],
  ['a 422 that does not retain the token', { error: { status: 422 }, response: { status: 422 } }],
] as const

const mockInitiate = (result: object) =>
  vi.mocked(initiateUpdateSmsMultiFactorAuthentication).mockResolvedValue(result as InitiateResult)
const mockVerify = (result: object) =>
  vi.mocked(verifyUpdateSmsMultiFactorAuthentication).mockResolvedValue(result as VerifyResult)

beforeEach(() => {
  vi.mocked(createServerApiClient).mockResolvedValue(client)
  vi.mocked(getStepUpToken).mockResolvedValue('token')
  mockInitiate({ response: { status: 200, ok: true } })
  mockVerify({ response: { status: 200, ok: true } })
})

describe.each(['update', 'add'] as const)('the %s flow', (flow) => {
  const paths = smsMfaFlowPaths[flow]
  const path = paths.root
  const confirmIdentityHref = (reason: 'expired' | 'unknownOutcome') =>
    getConfirmIdentityPageHref({ returnTo: path, reason })

  describe('sendSmsMfaCode', () => {
    const send = () => sendSmsMfaCode({ flow, phoneNumber: ' 07123456789 ' })

    it('sends the code, keeps the token and moves on to check-your-phone', async () => {
      await expect(send()).rejects.toThrow()

      expect(initiateUpdateSmsMultiFactorAuthentication).toHaveBeenCalledExactlyOnceWith({
        client,
        body: { phoneNumber: '07123456789' },
        headers,
      })
      expect(clearStepUpToken).not.toHaveBeenCalled()
      expect(redirect).toHaveBeenCalledExactlyOnceWith(paths.checkYourPhone)
    })

    it('asks the user to confirm their identity again when the token has gone', async () => {
      vi.mocked(getStepUpToken).mockResolvedValue(undefined)

      await expect(send()).rejects.toThrow()

      expect(initiateUpdateSmsMultiFactorAuthentication).not.toHaveBeenCalled()
      expect(redirect).toHaveBeenCalledExactlyOnceWith(
        confirmIdentityHref('expired'),
        RedirectType.replace,
      )
    })

    it('drops a rejected token and asks the user to confirm their identity again', async () => {
      mockInitiate(reauthenticationRequired)

      await expect(send()).rejects.toThrow()

      expect(clearStepUpToken).toHaveBeenCalledExactlyOnceWith({ path })
      expect(redirect).toHaveBeenCalledExactlyOnceWith(
        confirmIdentityHref('expired'),
        RedirectType.replace,
      )
    })

    it.each([
      [422, 'codeNotSent'],
      [429, 'tooManyRequests'],
    ] as const)('keeps a token retained with a %i', async (status, expected) => {
      mockInitiate(retained(status))

      await expect(send()).resolves.toEqual({ status: expected })

      expect(clearStepUpToken).not.toHaveBeenCalled()
      expect(redirect).not.toHaveBeenCalled()
    })

    it('keeps the token when the number is refused', async () => {
      mockInitiate({ error: 'The supplied phone number is invalid.', response: { status: 400 } })

      await expect(send()).resolves.toEqual({ status: 'invalidPhoneNumber' })

      expect(clearStepUpToken).not.toHaveBeenCalled()
    })

    it.each(unknownOutcomes)('drops the token when the API returns %s', async (_, result) => {
      mockInitiate(result)

      await expect(send()).rejects.toThrow()

      expect(clearStepUpToken).toHaveBeenCalledExactlyOnceWith({ path })
      expect(redirect).toHaveBeenCalledExactlyOnceWith(
        confirmIdentityHref('unknownOutcome'),
        RedirectType.replace,
      )
    })
  })

  describe('verifySmsMfaCode', () => {
    const verify = () => verifySmsMfaCode({ flow, code: '123 456' })

    it('verifies the normalised code, drops the token and returns to manage details', async () => {
      await expect(verify()).rejects.toThrow()

      expect(verifyUpdateSmsMultiFactorAuthentication).toHaveBeenCalledExactlyOnceWith({
        client,
        body: { code: '123456' },
        headers,
      })
      expect(clearStepUpToken).toHaveBeenCalledExactlyOnceWith({ path })
      expect(redirect).toHaveBeenCalledExactlyOnceWith(
        buildMyDetailsHref({ mfaUpdated: 'secondary' }),
        RedirectType.replace,
      )
    })

    it('asks the user to confirm their identity again when the token has gone', async () => {
      vi.mocked(getStepUpToken).mockResolvedValue(undefined)

      await expect(verify()).rejects.toThrow()

      expect(verifyUpdateSmsMultiFactorAuthentication).not.toHaveBeenCalled()
      expect(redirect).toHaveBeenCalledExactlyOnceWith(
        confirmIdentityHref('expired'),
        RedirectType.replace,
      )
    })

    it('drops a rejected token and asks the user to confirm their identity again', async () => {
      mockVerify(reauthenticationRequired)

      await expect(verify()).rejects.toThrow()

      expect(clearStepUpToken).toHaveBeenCalledExactlyOnceWith({ path })
      expect(redirect).toHaveBeenCalledExactlyOnceWith(
        confirmIdentityHref('expired'),
        RedirectType.replace,
      )
    })

    it.each([
      [400, 'invalidCode'],
      [429, 'tooManyRequests'],
    ] as const)('keeps a token retained with a %i', async (status, expected) => {
      mockVerify(retained(status))

      await expect(verify()).resolves.toEqual({ status: expected })

      expect(clearStepUpToken).not.toHaveBeenCalled()
      expect(redirect).not.toHaveBeenCalled()
    })

    it.each(unknownOutcomes)('drops the token when the API returns %s', async (_, result) => {
      mockVerify(result)

      await expect(verify()).rejects.toThrow()

      expect(clearStepUpToken).toHaveBeenCalledExactlyOnceWith({ path })
      expect(redirect).toHaveBeenCalledExactlyOnceWith(
        confirmIdentityHref('unknownOutcome'),
        RedirectType.replace,
      )
    })
  })
})

describe('invalid arguments', () => {
  it.each([
    [
      'an unknown flow',
      () => sendSmsMfaCode({ flow: 'other' as 'add', phoneNumber: '07123456789' }),
    ],
    ['a blank number', () => sendSmsMfaCode({ flow: 'add', phoneNumber: ' ' })],
    ['a malformed code', () => verifySmsMfaCode({ flow: 'add', code: '12345' })],
  ])('rejects %s without calling the API', async (_, call) => {
    await expect(call()).resolves.toEqual({ status: 'error' })

    expect(initiateUpdateSmsMultiFactorAuthentication).not.toHaveBeenCalled()
    expect(verifyUpdateSmsMultiFactorAuthentication).not.toHaveBeenCalled()
  })
})
