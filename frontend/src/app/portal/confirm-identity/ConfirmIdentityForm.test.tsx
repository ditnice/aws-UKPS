import { createEvent, fireEvent, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { startReauthentication, type ReauthenticationChallengeDto } from '@/client/generated'
import { fakeReauthenticationChallengeDto } from '@/client/generated/@faker-js/faker.gen'
import { errorMessages } from '@/lib/form/errorMessages'

import { confirmIdentityAction, type ConfirmIdentityActionResult } from './confirmIdentityAction'
import { ConfirmIdentityProvider } from './ConfirmIdentityContext'
import { ConfirmIdentityForm } from './ConfirmIdentityForm'
import { getConfirmIdentityRequestNewCodePageHref } from './request-new-code/navigation'

import type { ComponentProps } from 'react'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))
// The real link always prevents the default, which would hide whether we blocked it.
vi.mock('next/link', () => ({
  default: ({ replace: _replace, ...props }: ComponentProps<'a'> & { replace?: boolean }) => (
    <a {...props} />
  ),
}))
vi.mock('./confirmIdentityAction', () => ({ confirmIdentityAction: vi.fn() }))
vi.mock('@/client/generated', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/client/generated')>()),
  startReauthentication: vi.fn(),
}))

type StartResult = Awaited<ReturnType<typeof startReauthentication>>

const returnTo = '/portal/protected'
const appChallenge: ReauthenticationChallengeDto = {
  ...fakeReauthenticationChallengeDto(),
  challengeType: 'MultiFactorAuthenticationRequired',
  alternativeMfaMethods: [],
}
const smsChallenge: ReauthenticationChallengeDto = {
  ...fakeReauthenticationChallengeDto(),
  challengeType: 'SmsMultiFactorAuthenticationRequired',
  alternativeMfaMethods: [],
}
const smsSentText = 'We have sent you a text message with a security code.'

const mockStart = (data: ReauthenticationChallengeDto) =>
  vi.mocked(startReauthentication).mockResolvedValue({ data } as StartResult)
const mockStartFailure = (status: number) =>
  vi
    .mocked(startReauthentication)
    .mockResolvedValue({ error: {}, response: new Response(null, { status }) } as StartResult)

let user: ReturnType<typeof userEvent.setup>

const clickButton = (name: string) => user.click(screen.getByRole('button', { name }))
const submitPassword = async () => {
  await user.type(screen.getByLabelText('Password'), 'secret')
  await clickButton('Continue')
}
const submitCode = async (code = '123456') => {
  const input = await screen.findByLabelText('Security code')
  await user.clear(input)
  await user.type(input, code)
  await clickButton('Continue')
}

beforeEach(() => {
  user = userEvent.setup()
  mockStart(appChallenge)
  render(<ConfirmIdentityForm returnTo={returnTo} />, { wrapper: ConfirmIdentityProvider })
})

describe('password step', () => {
  it('requires a password', async () => {
    await clickButton('Continue')

    expect(screen.getByText(errorMessages.passwordRequired)).toBeVisible()
    expect(startReauthentication).not.toHaveBeenCalled()
  })

  it('moves on to the code', async () => {
    await submitPassword()

    expect(await screen.findByLabelText('Security code')).toHaveFocus()
    expect(screen.getByText('Enter the code from your chosen authenticator.')).toBeVisible()
    expect(startReauthentication).toHaveBeenCalledExactlyOnceWith({
      body: { password: 'secret', preference: undefined },
      credentials: 'include',
    })
  })

  it.each([
    [400, errorMessages.incorrectPassword],
    [403, errorMessages.mfaRequiredToConfirmIdentity],
    [429, errorMessages.tooManyIdentityAttempts],
    [500, errorMessages.genericWithRetry],
  ])('shows an error for a %s response', async (status, message) => {
    mockStartFailure(status)

    await submitPassword()

    expect(await screen.findByText(message)).toBeVisible()
    expect(screen.getByLabelText('Password')).toBeVisible()
  })

  it('shows an error when the request throws', async () => {
    vi.mocked(startReauthentication).mockRejectedValue(new Error('offline'))

    await submitPassword()

    expect(await screen.findByText(errorMessages.genericWithRetry)).toBeVisible()
  })
})

describe('code step', () => {
  it('validates the code', async () => {
    await submitPassword()
    await submitCode('123')

    expect(screen.getByText(errorMessages.securityCodeFormat)).toBeVisible()
    expect(confirmIdentityAction).not.toHaveBeenCalled()
  })

  it('confirms the code against the challenge', async () => {
    vi.mocked(confirmIdentityAction).mockResolvedValue({ status: 'invalidCode' })

    await submitPassword()
    await submitCode('123 456')

    expect(confirmIdentityAction).toHaveBeenCalledExactlyOnceWith({
      authenticationSession: appChallenge.authenticationSession,
      challengeType: appChallenge.challengeType,
      code: '123456',
      returnTo,
    })
  })

  it.each([
    ['invalidCode', errorMessages.incorrectMfaCode],
    ['tooManyRequests', errorMessages.tooManyIdentityAttempts],
    ['error', errorMessages.mfaCodeVerificationFailed],
  ] as const)('shows an error for %s', async (status, message) => {
    vi.mocked(confirmIdentityAction).mockResolvedValue({ status })

    await submitPassword()
    await submitCode()

    expect(await screen.findByText(message)).toBeVisible()
  })

  it('returns to the password after repeated invalid codes', async () => {
    vi.mocked(confirmIdentityAction).mockResolvedValue({ status: 'invalidCode' })

    await submitPassword()
    await submitCode()
    await submitCode()
    expect(screen.getByLabelText('Security code')).toBeVisible()
    await submitCode()

    expect(await screen.findByText(errorMessages.tooManyInvalidMfaCodes)).toBeVisible()
    expect(screen.getByLabelText('Password')).toHaveValue('')
    expect(confirmIdentityAction).toHaveBeenCalledTimes(3)
  })

  it('shows an error when the action throws', async () => {
    vi.mocked(confirmIdentityAction).mockRejectedValue(new Error('offline'))

    await submitPassword()
    await submitCode()

    expect(await screen.findByText(errorMessages.mfaCodeVerificationFailed)).toBeVisible()
  })

  it('links to requesting a new text message', async () => {
    mockStart(smsChallenge)
    await submitPassword()

    expect(
      await screen.findByRole('link', { name: 'Not received a text message?' }),
    ).toHaveAttribute('href', getConfirmIdentityRequestNewCodePageHref({ returnTo }))
  })

  it('blocks requesting a new text message while a code is being checked', async () => {
    let resolve: (result: ConfirmIdentityActionResult) => void = () => {}
    const promise = new Promise<ConfirmIdentityActionResult>((res) => {
      resolve = res
    })
    vi.mocked(confirmIdentityAction).mockReturnValue(promise)
    mockStart(smsChallenge)
    await submitPassword()
    await submitCode()

    const link = screen.getByRole('link', { name: 'Not received a text message?' })
    expect(link).toHaveAttribute('aria-disabled', 'true')
    const click = createEvent.click(link)
    fireEvent(link, click)
    expect(click.defaultPrevented).toBe(true)

    resolve({ status: 'invalidCode' })
    await waitFor(() => expect(link).toHaveAttribute('aria-disabled', 'false'))
  })

  it('switches to another method', async () => {
    mockStart({
      ...appChallenge,
      alternativeMfaMethods: [
        { $type: 'MfaMethod', method: 'Sms' },
        { $type: 'AccountRecoveryResetMfa' },
      ],
    })
    await submitPassword()
    await screen.findByLabelText('Security code')
    mockStart(smsChallenge)

    await clickButton('Get a code by text message instead')

    expect(await screen.findByText(smsSentText)).toBeVisible()
    expect(startReauthentication).toHaveBeenLastCalledWith({
      body: { password: 'secret', preference: 'Sms' },
      credentials: 'include',
    })
  })

  it.each([
    [429, errorMessages.tooManyIdentityAttempts],
    [500, errorMessages.mfaCodeRequestFailed],
  ])('shows an error when switching method returns %s', async (status, message) => {
    mockStart({ ...appChallenge, alternativeMfaMethods: [{ $type: 'MfaMethod', method: 'Sms' }] })
    await submitPassword()
    await screen.findByLabelText('Security code')
    mockStartFailure(status)

    await clickButton('Get a code by text message instead')

    expect(await screen.findByText(message)).toBeVisible()
  })

  it('clears a code error when switching method fails', async () => {
    mockStart({ ...appChallenge, alternativeMfaMethods: [{ $type: 'MfaMethod', method: 'Sms' }] })
    await submitPassword()
    await submitCode('123')
    expect(await screen.findByText(errorMessages.securityCodeFormat)).toBeVisible()
    mockStartFailure(500)

    await clickButton('Get a code by text message instead')

    expect(await screen.findByText(errorMessages.mfaCodeRequestFailed)).toBeVisible()
    expect(screen.queryByText(errorMessages.securityCodeFormat)).not.toBeInTheDocument()
  })

  it('starts again from an empty password', async () => {
    await submitPassword()
    await screen.findByLabelText('Security code')

    await clickButton('Start again')

    expect(screen.getByLabelText('Password')).toHaveValue('')
  })
})
