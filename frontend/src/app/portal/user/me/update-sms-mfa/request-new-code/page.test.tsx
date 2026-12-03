import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import {
  initiateUpdateSmsMultiFactorAuthentication,
  resendUpdateSmsMultiFactorAuthenticationCode,
} from '@/client/generated/sdk.gen'
import { reauthenticationRequiredProblemType } from '@/lib/auth/step-up/constants'

import RequestNewCode from './page'

const { pushMock } = vi.hoisted(() => ({ pushMock: vi.fn() }))
vi.mock('next/navigation', () => ({ useRouter: () => ({ push: pushMock }) }))
vi.mock('@/client/generated/sdk.gen', () => ({
  initiateUpdateSmsMultiFactorAuthentication: vi.fn(),
  resendUpdateSmsMultiFactorAuthenticationCode: vi.fn(),
}))

const forbidden = {
  data: undefined,
  error: { type: reauthenticationRequiredProblemType, title: 'Re-authentication required.' },
  response: new Response(null, { status: 403 }),
} as never

describe('RequestNewCode', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    sessionStorage.clear()
  })

  it('sends the user to confirm their identity when changing the number needs a new token', async () => {
    vi.mocked(initiateUpdateSmsMultiFactorAuthentication).mockResolvedValue(forbidden)
    const user = userEvent.setup()
    render(<RequestNewCode />)

    await user.type(screen.getByLabelText('Mobile number'), '07123 123123')
    await user.click(screen.getByRole('button', { name: 'Request a new code' }))

    expect(pushMock).toHaveBeenCalledWith(
      '/portal/user/me/confirm-identity?returnTo=%2Fportal%2Fuser%2Fme%2Fupdate-sms-mfa%2Frequest-new-code',
    )
  })

  it('does not ask for a new token to resend a code to the same number', async () => {
    sessionStorage.setItem('changeSmsMfa', JSON.stringify({ phoneNumber: '07123 123123' }))
    vi.mocked(resendUpdateSmsMultiFactorAuthenticationCode).mockResolvedValue(forbidden)
    const user = userEvent.setup()
    render(<RequestNewCode />)

    await user.click(screen.getByRole('button', { name: 'Request a new code' }))

    expect(resendUpdateSmsMultiFactorAuthenticationCode).toHaveBeenCalled()
    expect(pushMock).not.toHaveBeenCalled()
  })
  it('shows an error, rather than asking to re-authenticate, for any other 403', async () => {
    vi.mocked(initiateUpdateSmsMultiFactorAuthentication).mockResolvedValue({
      data: undefined,
      error: { error: 'Request origin is not allowed.' },
      response: new Response(null, { status: 403 }),
    } as never)
    const user = userEvent.setup()
    render(<RequestNewCode />)

    await user.type(screen.getByLabelText('Mobile number'), '07123 123123')
    await user.click(screen.getByRole('button', { name: 'Request a new code' }))

    expect(pushMock).not.toHaveBeenCalled()
    expect(
      await screen.findByText('We could not request a new security code. Try again later.'),
    ).toBeInTheDocument()
  })
})
