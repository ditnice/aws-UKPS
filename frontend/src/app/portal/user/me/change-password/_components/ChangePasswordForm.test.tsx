import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useRouter } from 'next/navigation'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { changePassword } from '@/client/generated'
import { errorMessages } from '@/lib/form/errorMessages'

import { ChangePasswordForm } from './ChangePasswordForm'

vi.mock('@/client/generated', () => ({
  changePassword: vi.fn(),
}))

vi.mock('next/navigation', () => ({
  useRouter: vi.fn(),
}))

describe('ChangePasswordForm', () => {
  const replace = vi.fn()
  const currentPassword = 'CurrentPassword123!'
  const newPassword = 'NewPassword123!'
  beforeEach(() => {
    vi.resetAllMocks()
    vi.mocked(useRouter).mockReturnValue({
      replace,
    } as unknown as ReturnType<typeof useRouter>)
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
    expect(changePassword).not.toHaveBeenCalled()
    expect(replace).not.toHaveBeenCalled()
  })

  it('displays a validation error when the current password is empty', async () => {
    const user = userEvent.setup()
    render(<ChangePasswordForm />)
    await user.type(screen.getByLabelText('New password'), newPassword)
    await user.click(screen.getByRole('button', { name: 'Reset password' }))
    expect(await screen.findByText(errorMessages.currentPasswordRequired)).toBeInTheDocument()
    expect(changePassword).not.toHaveBeenCalled()
  })

  it('displays a validation error when the new password is empty', async () => {
    const user = userEvent.setup()
    render(<ChangePasswordForm />)
    await user.type(screen.getByLabelText('Current password'), currentPassword)
    await user.click(screen.getByRole('button', { name: 'Reset password' }))
    expect(await screen.findByText(errorMessages.newPasswordRequired)).toBeInTheDocument()
    expect(changePassword).not.toHaveBeenCalled()
  })

  it('changes the password and redirects to the manage details page', async () => {
    vi.mocked(changePassword).mockResolvedValue({
      data: undefined,
      error: undefined,
    })
    render(<ChangePasswordForm />)
    await completeForm()
    await waitFor(() => {
      expect(changePassword).toHaveBeenCalledExactlyOnceWith({
        body: {
          currentPassword,
          newPassword,
        },
        credentials: 'include',
      })
      expect(replace).toHaveBeenCalledExactlyOnceWith('/portal/user/me')
    })
  })

  it('displays an error when the current password is incorrect', async () => {
    vi.mocked(changePassword).mockResolvedValue({
      data: undefined,
      error: {
        status: 400,
        title: 'Incorrect password',
        errors: {
          CurrentPassword: ['The current password is incorrect'],
        },
      },
    })
    render(<ChangePasswordForm />)
    await completeForm()
    expect(await screen.findByText('The current password is incorrect')).toBeInTheDocument()
    expect(replace).not.toHaveBeenCalled()
  })

  it('displays an error when the new password does not meet the password requirements', async () => {
    vi.mocked(changePassword).mockResolvedValue({
      data: undefined,
      error: {
        status: 400,
        title: 'Invalid password',
        errors: {
          NewPassword: ['The new password does not meet the password requirements'],
        },
      },
    })
    render(<ChangePasswordForm />)
    await completeForm()
    expect(
      await screen.findByText('The new password does not meet the password requirements'),
    ).toBeInTheDocument()
    expect(replace).not.toHaveBeenCalled()
  })

  it('displays an error when the new password has previously been used', async () => {
    vi.mocked(changePassword).mockResolvedValue({
      data: undefined,
      error: {
        status: 400,
        title: 'Invalid password',
        errors: {
          NewPassword: ['Your new password cannot be the same as a previous password'],
        },
      },
    })
    render(<ChangePasswordForm />)
    await completeForm()
    expect(
      await screen.findByText('Your new password cannot be the same as a previous password'),
    ).toBeInTheDocument()
    expect(replace).not.toHaveBeenCalled()
  })

  it('displays an error when too many password change requests have been made', async () => {
    const errorMessage = 'Too many password change requests have been made. Please try again later.'
    vi.mocked(changePassword).mockResolvedValue({
      data: undefined,
      error: {
        status: 429,
        title: 'Too many requests',
        detail: errorMessage,
      },
    })
    render(<ChangePasswordForm />)
    await completeForm()
    expect(await screen.findByText(errorMessage)).toBeInTheDocument()
    expect(replace).not.toHaveBeenCalled()
  })

  it('displays a fallback error when the rate limit response has no detail', async () => {
    vi.mocked(changePassword).mockResolvedValue({
      data: undefined,
      error: {
        status: 429,
        title: 'Too many requests',
      },
    })
    render(<ChangePasswordForm />)
    await completeForm()
    expect(
      await screen.findByText('Too many password change requests. Please try again later.'),
    ).toBeInTheDocument()
    expect(replace).not.toHaveBeenCalled()
  })

  it('displays a generic error when the password change fails unexpectedly', async () => {
    vi.mocked(changePassword).mockResolvedValue({
      data: undefined,
      error: {
        status: 500,
        title: 'Internal server error',
      },
    })
    render(<ChangePasswordForm />)
    await completeForm()
    expect(
      await screen.findByText('Unable to change your password. Please try again later.'),
    ).toBeInTheDocument()
    expect(replace).not.toHaveBeenCalled()
  })
})
