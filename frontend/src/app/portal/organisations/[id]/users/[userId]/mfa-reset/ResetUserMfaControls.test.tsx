import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { resetUserMfa } from '@/client/generated'
import { router } from '@/test-utils/nextNavigation'

import ResetUserMfaControls from './ResetUserMfaControls'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

vi.mock('@/client/generated', () => ({
  resetUserMfa: vi.fn(),
}))

type ResetUserMfaResult = Awaited<ReturnType<typeof resetUserMfa>>

const mockReset = (result: Partial<ResetUserMfaResult>) =>
  vi.mocked(resetUserMfa).mockResolvedValue(result as ResetUserMfaResult)

const getResetButton = () => screen.getByRole('button', { name: 'Reset MFA' })
const getCancelLink = () => screen.getByRole('link', { name: 'Cancel' })
const getActionError = () => screen.queryByTestId('action-error')

let user: ReturnType<typeof userEvent.setup>

beforeEach(() => {
  user = userEvent.setup()
  mockReset({ data: { recoveryEmailSent: true } })
  render(<ResetUserMfaControls organisationId={12} userId={34} />)
})

describe('ResetUserMfaControls', () => {
  it('does not render an error by default', () => {
    expect(getActionError()).toBeNull()
  })

  it('resets the MFA of the user', async () => {
    await user.click(getResetButton())

    expect(resetUserMfa).toHaveBeenCalledExactlyOnceWith({ path: { userId: 34 } })
  })

  it('navigates to the user details with a success banner when the email was sent', async () => {
    await user.click(getResetButton())

    await waitFor(() =>
      expect(router.push).toHaveBeenCalledExactlyOnceWith(
        '/portal/organisations/12/users/34/details?mfaReset=emailSent',
      ),
    )
  })

  it('navigates to the user details with a warning banner when the email was not sent', async () => {
    mockReset({ data: { recoveryEmailSent: false } })

    await user.click(getResetButton())

    await waitFor(() =>
      expect(router.push).toHaveBeenCalledExactlyOnceWith(
        '/portal/organisations/12/users/34/details?mfaReset=emailNotSent',
      ),
    )
  })

  it('shows an error and stays on the page on failure', async () => {
    mockReset({ error: {} })

    await user.click(getResetButton())

    await waitFor(() => expect(getActionError()).toBeInTheDocument())
    expect(router.push).not.toHaveBeenCalled()
  })

  it('navigates back without following the link when cancel is clicked', async () => {
    const onClick = vi.fn((event: Event) => {
      expect(event.defaultPrevented).toBe(true)
    })
    document.addEventListener('click', onClick, { once: true })

    await user.click(getCancelLink())

    expect(onClick).toHaveBeenCalledOnce()
    expect(router.back).toHaveBeenCalledOnce()
  })
})
