import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { buildSignInHref } from '@/lib/auth/routing'
import { refreshSession } from '@/lib/auth/sessionRefresh'
import { errorMessages } from '@/lib/form/errorMessages'
import { router } from '@/test-utils/nextNavigation'

import { changePasswordAction } from '../changePasswordAction'
import { buildChangePasswordHref } from '../navigations'

import { ChangePasswordForm } from './ChangePasswordForm'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))
vi.mock('@/lib/auth/sessionRefresh', () => ({ refreshSession: vi.fn() }))
vi.mock('../changePasswordAction', () => ({ changePasswordAction: vi.fn() }))

describe('ChangePasswordForm', () => {
  const currentPassword = 'CurrentPassword123!'
  const newPassword = 'NewPassword123!'
  beforeEach(() => {
    vi.mocked(refreshSession).mockResolvedValue('renewed')
    vi.mocked(changePasswordAction).mockResolvedValue({ status: 'error' })
  })
  async function completeForm() {
    const user = userEvent.setup()
    await user.type(screen.getByLabelText('Current password'), currentPassword)
    await user.type(screen.getByLabelText('New password'), newPassword)
    await user.click(screen.getByRole('button', { name: 'Reset password' }))
  }

  it('renders the change password form', () => {
    render(<ChangePasswordForm />)
    expect(screen.getByLabelText('Current password')).toBeInTheDocument()
    expect(screen.getByLabelText('New password')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Reset password' })).toBeInTheDocument()
  })

  it('displays validation errors when both password fields are empty', async () => {
    const user = userEvent.setup()
    render(<ChangePasswordForm />)
    await user.click(screen.getByRole('button', { name: 'Reset password' }))
    expect(await screen.findByText(errorMessages.currentPasswordRequired)).toBeInTheDocument()
    expect(await screen.findByText(errorMessages.newPasswordRequired)).toBeInTheDocument()
    expect(changePasswordAction).not.toHaveBeenCalled()
  })

  it('displays a validation error when the current password is empty', async () => {
    const user = userEvent.setup()
    render(<ChangePasswordForm />)
    await user.type(screen.getByLabelText('New password'), newPassword)
    await user.click(screen.getByRole('button', { name: 'Reset password' }))
    expect(await screen.findByText(errorMessages.currentPasswordRequired)).toBeInTheDocument()
    expect(changePasswordAction).not.toHaveBeenCalled()
  })

  it('displays a validation error when the new password is empty', async () => {
    const user = userEvent.setup()
    render(<ChangePasswordForm />)
    await user.type(screen.getByLabelText('Current password'), currentPassword)
    await user.click(screen.getByRole('button', { name: 'Reset password' }))
    expect(await screen.findByText(errorMessages.newPasswordRequired)).toBeInTheDocument()
    expect(changePasswordAction).not.toHaveBeenCalled()
  })

  it('renews the session before submitting', async () => {
    render(<ChangePasswordForm />)
    await completeForm()
    expect(refreshSession).toHaveBeenCalledBefore(vi.mocked(changePasswordAction))
  })

  it('goes to sign in without submitting when the session has ended', async () => {
    vi.mocked(refreshSession).mockResolvedValue('expired')
    render(<ChangePasswordForm />)
    await completeForm()
    const signInHref = buildSignInHref(buildChangePasswordHref())
    expect(router.replace).toHaveBeenCalledExactlyOnceWith(signInHref)
    expect(changePasswordAction).not.toHaveBeenCalled()
  })

  it.each(['csrfFailed', 'unavailable'] as const)(
    'displays an error without submitting when renewal is %s',
    async (outcome) => {
      vi.mocked(refreshSession).mockResolvedValue(outcome)
      render(<ChangePasswordForm />)
      await completeForm()
      expect(await screen.findByText(errorMessages.changePasswordFailed)).toBeInTheDocument()
      expect(changePasswordAction).not.toHaveBeenCalled()
    },
  )

  it('submits both passwords', async () => {
    render(<ChangePasswordForm />)
    await completeForm()
    expect(changePasswordAction).toHaveBeenCalledExactlyOnceWith({ currentPassword, newPassword })
  })

  it.each([
    [{ status: 'invalid', currentPassword: 'Wrong password' }, 'Wrong password'],
    [{ status: 'invalid', newPassword: 'Weak password' }, 'Weak password'],
    [{ status: 'tooManyRequests' }, errorMessages.tooManyChangePasswordAttempts],
    [{ status: 'outcomeUnknown' }, errorMessages.changePasswordOutcomeUnknown],
    [{ status: 'error' }, errorMessages.changePasswordFailed],
  ] as const)('displays the error for %o', async (result, message) => {
    vi.mocked(changePasswordAction).mockResolvedValue(result)
    render(<ChangePasswordForm />)
    await completeForm()
    expect(await screen.findByText(message)).toBeInTheDocument()
  })

  it('can be resubmitted after the change is refused', async () => {
    vi.mocked(changePasswordAction).mockResolvedValue({
      status: 'invalid',
      currentPassword: 'Wrong password',
    })
    render(<ChangePasswordForm />)
    await completeForm()
    await screen.findByText('Wrong password')
    await userEvent.click(screen.getByRole('button', { name: 'Reset password' }))
    expect(changePasswordAction).toHaveBeenCalledTimes(2)
  })

  it('says the password may have changed when the action throws', async () => {
    vi.mocked(changePasswordAction).mockRejectedValue(new Error('network'))
    render(<ChangePasswordForm />)
    await completeForm()
    expect(await screen.findByText(errorMessages.changePasswordOutcomeUnknown)).toBeInTheDocument()
  })
})
