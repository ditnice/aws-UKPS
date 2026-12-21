import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'

import {
  initiateUpdateSmsMultiFactorAuthentication,
  resendUpdateSmsMultiFactorAuthenticationCode,
} from '@/client/generated/sdk.gen'
import { errorMessages } from '@/lib/form/errorMessages'
import { router } from '@/test-utils/nextNavigation'

import { smsMfaFlowPaths } from './flows'
import { RequestNewCodeForm } from './RequestNewCodeForm'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))
vi.mock('@/client/generated/sdk.gen', () => ({
  initiateUpdateSmsMultiFactorAuthentication: vi.fn(),
  resendUpdateSmsMultiFactorAuthenticationCode: vi.fn(),
}))

type ResendResult = Awaited<ReturnType<typeof resendUpdateSmsMultiFactorAuthenticationCode>>
type InitiateResult = Awaited<ReturnType<typeof initiateUpdateSmsMultiFactorAuthentication>>

const { checkYourPhone } = smsMfaFlowPaths.update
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
  it('resends the code when no new number is given', async () => {
    vi.mocked(resendUpdateSmsMultiFactorAuthenticationCode).mockResolvedValue({} as ResendResult)

    await requestCode()

    expect(resendUpdateSmsMultiFactorAuthenticationCode).toHaveBeenCalledExactlyOnceWith({
      credentials: 'include',
    })
    expect(initiateUpdateSmsMultiFactorAuthentication).not.toHaveBeenCalled()
    expect(router.push).toHaveBeenCalledExactlyOnceWith(checkYourPhone)
  })

  it('sends the code to a new number', async () => {
    vi.mocked(initiateUpdateSmsMultiFactorAuthentication).mockResolvedValue({} as InitiateResult)

    await requestCode({ phoneNumber: NEW_PHONE_NUMBER })

    expect(initiateUpdateSmsMultiFactorAuthentication).toHaveBeenCalledExactlyOnceWith({
      body: { phoneNumber: NEW_PHONE_NUMBER },
      credentials: 'include',
    })
    expect(resendUpdateSmsMultiFactorAuthenticationCode).not.toHaveBeenCalled()
    expect(router.push).toHaveBeenCalledExactlyOnceWith(checkYourPhone)
  })

  it('rejects an invalid new number without calling the API', async () => {
    await requestCode({ phoneNumber: '123' })

    expect(await screen.findByText(errorMessages.phoneFormat)).toBeVisible()
    expect(initiateUpdateSmsMultiFactorAuthentication).not.toHaveBeenCalled()
    expect(resendUpdateSmsMultiFactorAuthenticationCode).not.toHaveBeenCalled()
  })

  it('shows a field error when the new number is refused', async () => {
    vi.mocked(initiateUpdateSmsMultiFactorAuthentication).mockResolvedValue({
      error: { detail: 'Bad request' },
      response: { status: 400 },
    } as InitiateResult)

    await requestCode({ phoneNumber: NEW_PHONE_NUMBER })

    expect(await screen.findByText(errorMessages.phoneFormat)).toBeVisible()
    expect(initiateUpdateSmsMultiFactorAuthentication).toHaveBeenCalledOnce()
    expect(router.push).not.toHaveBeenCalled()
  })

  it.each([
    [{ detail: 'Slow down' }, 'Slow down'],
    [{}, errorMessages.mfaCodeRequestFailed],
  ])('shows an error when the code is refused with %o', async (error, message) => {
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
