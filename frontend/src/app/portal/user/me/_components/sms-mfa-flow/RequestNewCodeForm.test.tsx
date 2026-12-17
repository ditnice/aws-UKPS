import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { resendUpdateSmsMultiFactorAuthenticationCode } from '@/client/generated/sdk.gen'
import { errorMessages } from '@/lib/form/errorMessages'
import { router } from '@/test-utils/nextNavigation'

import { smsMfaFlowPaths } from './flows'
import { renewSessionForAction } from './renewSessionForAction'
import { RequestNewCodeForm } from './RequestNewCodeForm'
import { sendSmsMfaCode } from './smsMfaActions'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))
vi.mock('@/client/generated/sdk.gen', () => ({
  resendUpdateSmsMultiFactorAuthenticationCode: vi.fn(),
}))
vi.mock('./smsMfaActions', () => ({ sendSmsMfaCode: vi.fn() }))
vi.mock('./renewSessionForAction', () => ({ renewSessionForAction: vi.fn() }))

type ResendResult = Awaited<ReturnType<typeof resendUpdateSmsMultiFactorAuthenticationCode>>

const { checkYourPhone, requestNewCode } = smsMfaFlowPaths.update
const NEW_PHONE_NUMBER = '07123456789'

const requestCode = async ({ phoneNumber }: { phoneNumber?: string } = {}) => {
  render(<RequestNewCodeForm flow="update" />)
  if (phoneNumber) {
    await userEvent.click(screen.getByText('Change where the text message is sent'))
    await userEvent.type(screen.getByLabelText(/Mobile number/i), phoneNumber)
  }
  await userEvent.click(screen.getByRole('button', { name: 'Request a new code' }))
}

describe('RequestNewCodeForm', () => {
  beforeEach(() => {
    vi.mocked(renewSessionForAction).mockResolvedValue(true)
  })

  it('resends the code when no new number is given', async () => {
    vi.mocked(resendUpdateSmsMultiFactorAuthenticationCode).mockResolvedValue({} as ResendResult)

    await requestCode()

    expect(resendUpdateSmsMultiFactorAuthenticationCode).toHaveBeenCalledExactlyOnceWith({
      credentials: 'include',
    })
    expect(sendSmsMfaCode).not.toHaveBeenCalled()
    expect(router.push).toHaveBeenCalledExactlyOnceWith(checkYourPhone)
  })

  it('sends the code to a new number without confirming identity again', async () => {
    vi.mocked(sendSmsMfaCode).mockResolvedValue({ status: 'codeNotSent' })

    await requestCode({ phoneNumber: NEW_PHONE_NUMBER })

    expect(renewSessionForAction).toHaveBeenCalledExactlyOnceWith({
      router,
      returnTo: requestNewCode,
    })
    expect(sendSmsMfaCode).toHaveBeenCalledExactlyOnceWith({
      flow: 'update',
      phoneNumber: NEW_PHONE_NUMBER,
    })
    expect(resendUpdateSmsMultiFactorAuthenticationCode).not.toHaveBeenCalled()
  })

  it('does not send to a new number when the session cannot be renewed', async () => {
    vi.mocked(renewSessionForAction).mockResolvedValue(false)

    await requestCode({ phoneNumber: NEW_PHONE_NUMBER })

    expect(await screen.findByText(errorMessages.mfaCodeRequestFailed)).toBeVisible()
    expect(sendSmsMfaCode).not.toHaveBeenCalled()
  })

  it('rejects an invalid new number without calling the API', async () => {
    await requestCode({ phoneNumber: '123' })

    expect(await screen.findByText(errorMessages.phoneFormat)).toBeVisible()
    expect(sendSmsMfaCode).not.toHaveBeenCalled()
    expect(resendUpdateSmsMultiFactorAuthenticationCode).not.toHaveBeenCalled()
  })

  it.each([
    ['invalidPhoneNumber', errorMessages.phoneFormat],
    ['tooManyRequests', errorMessages.tooManyMfaCodeRequests],
    ['codeNotSent', errorMessages.mfaCodeRequestFailed],
    ['error', errorMessages.mfaCodeRequestFailed],
  ] as const)('shows an error when sending to a new number gives %s', async (status, message) => {
    vi.mocked(sendSmsMfaCode).mockResolvedValue({ status })

    await requestCode({ phoneNumber: NEW_PHONE_NUMBER })

    expect(await screen.findByText(message)).toBeVisible()
    expect(router.push).not.toHaveBeenCalled()
  })

  it.each([
    [{ detail: 'Slow down' }, 'Slow down'],
    [{}, errorMessages.mfaCodeRequestFailed],
  ])('shows an error when the resend is refused with %o', async (error, message) => {
    vi.mocked(resendUpdateSmsMultiFactorAuthenticationCode).mockResolvedValue({
      error,
    } as ResendResult)

    await requestCode()

    expect(await screen.findByText(message)).toBeVisible()
    expect(router.push).not.toHaveBeenCalled()
  })

  it('shows an error when the request throws', async () => {
    vi.mocked(resendUpdateSmsMultiFactorAuthenticationCode).mockRejectedValue(new Error('offline'))

    await requestCode()

    expect(await screen.findByText(errorMessages.mfaCodeRequestFailed)).toBeVisible()
  })
})
