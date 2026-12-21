import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'

import { getConfirmIdentityPageHref } from '@/app/portal/confirm-identity/navigation'
import { resendUpdateSmsMultiFactorAuthenticationCode } from '@/client/generated/sdk.gen'
import { errorMessages } from '@/lib/form/errorMessages'
import { router } from '@/test-utils/nextNavigation'

import { smsMfaFlowPaths } from './flows'
import { RequestNewCodeForm } from './RequestNewCodeForm'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))
vi.mock('@/client/generated/sdk.gen', () => ({
  resendUpdateSmsMultiFactorAuthenticationCode: vi.fn(),
}))

type ResendResult = Awaited<ReturnType<typeof resendUpdateSmsMultiFactorAuthenticationCode>>

const { checkYourPhone, root } = smsMfaFlowPaths.update

const requestCode = async () => {
  render(<RequestNewCodeForm flow="update" />)
  await userEvent.click(screen.getByRole('button', { name: 'Request a new code' }))
}

describe('RequestNewCodeForm', () => {
  it('resends the code', async () => {
    vi.mocked(resendUpdateSmsMultiFactorAuthenticationCode).mockResolvedValue({} as ResendResult)

    await requestCode()

    expect(resendUpdateSmsMultiFactorAuthenticationCode).toHaveBeenCalledExactlyOnceWith({
      credentials: 'include',
    })
    expect(router.push).toHaveBeenCalledExactlyOnceWith(checkYourPhone)
  })

  it('links to confirming identity again to change the number', () => {
    render(<RequestNewCodeForm flow="update" />)

    expect(screen.getByRole('link', { name: 'Change your mobile number' })).toHaveAttribute(
      'href',
      getConfirmIdentityPageHref({ returnTo: root }),
    )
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
