import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { errorMessages } from '@/lib/form/errorMessages'
import { router, unstable_rethrow } from '@/test-utils/nextNavigation'

import { CheckYourPhoneForm } from './CheckYourPhoneForm'
import { getChangePhoneNumberHref, smsMfaFlowPaths } from './flows'
import { renewSessionForAction } from './renewSessionForAction'
import { verifySmsMfaCode } from './smsMfaActions'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))
vi.mock('./smsMfaActions', () => ({ verifySmsMfaCode: vi.fn() }))
vi.mock('./renewSessionForAction', () => ({ renewSessionForAction: vi.fn() }))

const submit = async (code = '123 456') => {
  const user = userEvent.setup()
  render(<CheckYourPhoneForm flow="add" />)
  await user.type(screen.getByLabelText(/Security code/i), code)
  await user.click(screen.getByRole('button', { name: 'Continue' }))
}

describe('CheckYourPhoneForm', () => {
  beforeEach(() => {
    vi.mocked(renewSessionForAction).mockResolvedValue(true)
  })

  it('links back to the phone number and to a new code', () => {
    render(<CheckYourPhoneForm flow="update" />)

    expect(screen.getByRole('heading', { name: 'Check your phone' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Back' })).toHaveAttribute(
      'href',
      getChangePhoneNumberHref('update'),
    )
    expect(screen.getByRole('link', { name: 'Not received text message?' })).toHaveAttribute(
      'href',
      smsMfaFlowPaths.update.requestNewCode,
    )
  })

  it('renews the session, then verifies the code', async () => {
    vi.mocked(verifySmsMfaCode).mockResolvedValue({ status: 'error' })

    await submit()

    await waitFor(() => {
      expect(verifySmsMfaCode).toHaveBeenCalledExactlyOnceWith({ flow: 'add', code: '123 456' })
    })
    expect(renewSessionForAction).toHaveBeenCalledExactlyOnceWith({
      router,
      returnTo: smsMfaFlowPaths.add.checkYourPhone,
    })
    expect(renewSessionForAction).toHaveBeenCalledBefore(vi.mocked(verifySmsMfaCode))
  })

  it('does not verify the code when the session cannot be renewed', async () => {
    vi.mocked(renewSessionForAction).mockResolvedValue(false)

    await submit()

    expect(await screen.findByText(errorMessages.mfaCodeVerificationFailed)).toBeVisible()
    expect(verifySmsMfaCode).not.toHaveBeenCalled()
  })

  it('shows a field error when the code is incorrect', async () => {
    vi.mocked(verifySmsMfaCode).mockResolvedValue({ status: 'invalidCode' })

    await submit()

    expect(await screen.findByText(errorMessages.incorrectMfaCode)).toBeVisible()
  })

  it('shows a throttling error when there are too many attempts', async () => {
    vi.mocked(verifySmsMfaCode).mockResolvedValue({ status: 'tooManyRequests' })

    await submit()

    expect(await screen.findByText(errorMessages.tooManyIdentityAttempts)).toBeVisible()
  })

  it.each([
    ['an error result', () => vi.mocked(verifySmsMfaCode).mockResolvedValue({ status: 'error' })],
    ['a throw', () => vi.mocked(verifySmsMfaCode).mockRejectedValue(new Error('network'))],
  ])('shows a generic error on %s', async (_, arrange) => {
    arrange()

    await submit()

    expect(await screen.findByText(errorMessages.mfaCodeVerificationFailed)).toBeVisible()
  })

  it('lets the redirect after verifying through', async () => {
    const redirectError = new Error('redirected')
    vi.mocked(verifySmsMfaCode).mockRejectedValue(redirectError)

    await submit()

    await waitFor(() => {
      expect(unstable_rethrow).toHaveBeenCalledWith(redirectError)
    })
  })
})
