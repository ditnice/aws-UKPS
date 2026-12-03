import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { initiateUpdateSmsMultiFactorAuthentication } from '@/client/generated/sdk.gen'
import { reauthenticationRequiredProblemType } from '@/lib/auth/step-up/constants'

import EnterPhoneNumber from './page'

const { pushMock } = vi.hoisted(() => ({ pushMock: vi.fn() }))
vi.mock('next/navigation', () => ({ useRouter: () => ({ push: pushMock }) }))
vi.mock('@/client/generated/sdk.gen', () => ({
  initiateUpdateSmsMultiFactorAuthentication: vi.fn(),
}))

const submitNumber = async () => {
  const user = userEvent.setup()
  render(<EnterPhoneNumber />)
  await user.type(screen.getByLabelText('Phone number'), '07123 123123')
  await user.click(screen.getByRole('button', { name: 'Continue' }))
}

describe('EnterPhoneNumber', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    sessionStorage.clear()
  })

  it('goes to check your phone when the number is accepted', async () => {
    vi.mocked(initiateUpdateSmsMultiFactorAuthentication).mockResolvedValue({
      data: undefined,
      error: undefined,
      response: new Response(null, { status: 200 }),
    } as never)

    await submitNumber()

    expect(pushMock).toHaveBeenCalledWith('/portal/user/me/update-sms-mfa/check-your-phone')
  })

  it('sends the user to confirm their identity when the step-up token is rejected', async () => {
    vi.mocked(initiateUpdateSmsMultiFactorAuthentication).mockResolvedValue({
      data: undefined,
      error: { type: reauthenticationRequiredProblemType, title: 'Re-authentication required.' },
      response: new Response(null, { status: 403 }),
    } as never)

    await submitNumber()

    expect(pushMock).toHaveBeenCalledWith(
      '/portal/user/me/confirm-identity?returnTo=%2Fportal%2Fuser%2Fme%2Fupdate-sms-mfa%2Fenter-phone-number',
    )
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })
  it('shows an error, rather than asking to re-authenticate, for any other 403', async () => {
    vi.mocked(initiateUpdateSmsMultiFactorAuthentication).mockResolvedValue({
      data: undefined,
      error: { error: 'Request origin is not allowed.' },
      response: new Response(null, { status: 403 }),
    } as never)

    await submitNumber()

    expect(pushMock).not.toHaveBeenCalled()
    expect(
      await screen.findByText('We could not update your phone number. Try again later.'),
    ).toBeInTheDocument()
  })
})
