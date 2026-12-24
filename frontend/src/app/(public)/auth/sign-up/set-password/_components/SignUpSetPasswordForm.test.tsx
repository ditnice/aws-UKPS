import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { useSignIn } from '@/app/(public)/auth/sign-in/_lib/useSignIn'
import { getSignInPageHref } from '@/app/(public)/auth/sign-in/navigations'
import { setupUser } from '@/client/generated/sdk.gen'
import { errorMessages } from '@/lib/form/errorMessages'
import { router } from '@/test-utils/nextNavigation'
import { fillInput } from '@/test-utils/userInteractions'

import { SignUpSetPasswordForm } from './SignUpSetPasswordForm'

const { push: mockPush } = router
const setupToken = 'test-setup-token'
const supportEmail = 'support@example.com'
const workEmail = 'name@example.com'
const signIn = vi.fn<ReturnType<typeof useSignIn>['signIn']>()

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

vi.mock('@/client/generated/sdk.gen', () => ({
  setupUser: vi.fn(),
}))

vi.mock('@/app/(public)/auth/sign-in/_lib/useSignIn', () => ({
  useSignIn: vi.fn(),
}))

beforeEach(() => {
  vi.mocked(setupUser).mockResolvedValue({
    data: { workEmail },
    error: undefined,
  })
  signIn.mockReset().mockResolvedValue(undefined)
  vi.mocked(useSignIn).mockReturnValue({ signIn })
})

afterEach(() => {
  vi.restoreAllMocks()
})

function renderForm() {
  render(<SignUpSetPasswordForm setupToken={setupToken} supportEmail={supportEmail} />)
}

async function enterPassword(password: string) {
  await fillInput(user, screen.getByLabelText('Password'), password)
}

async function clickContinue() {
  await user.click(screen.getByRole('button', { name: 'Continue' }))
}

let user: ReturnType<typeof userEvent.setup>

beforeEach(() => {
  user = userEvent.setup()
})

describe('SignUpSetPasswordForm', () => {
  it('renders the set password controls', () => {
    renderForm()

    expect(screen.getByText('Your password must:')).toBeInTheDocument()
    expect(screen.getByText('be at least 8 characters long')).toBeInTheDocument()
    expect(screen.getByLabelText('Password')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Continue' })).toBeInTheDocument()
  })

  it('sets autocomplete for a new password', () => {
    renderForm()

    expect(screen.getByLabelText('Password').getAttribute('autocomplete')).toBe('new-password')
  })

  it('shows a required validation error when submitted empty', async () => {
    renderForm()

    await clickContinue()

    expect(await screen.findByText('Enter your password')).toBeInTheDocument()
  })

  it('shows a minimum length validation error for a short password', async () => {
    renderForm()

    await enterPassword('1234567')
    await clickContinue()

    expect(
      await screen.findByText('Password must be at least 8 characters long'),
    ).toBeInTheDocument()
    expect(setupUser).not.toHaveBeenCalled()
  })

  it('accepts a password at the minimum length', async () => {
    renderForm()

    await enterPassword('12345678')
    await clickContinue()

    await waitFor(() => {
      expect(screen.queryByText('Enter your password')).toBeNull()
      expect(screen.queryByText('Password must be at least 8 characters long')).toBeNull()
      expect(setupUser).toHaveBeenCalledOnce()
    })
  })

  it('accepts a password at the maximum length', async () => {
    renderForm()

    await enterPassword('a'.repeat(256))
    await clickContinue()

    await waitFor(() => {
      expect(setupUser).toHaveBeenCalledOnce()
    })
  })

  it('shows a maximum length validation error for a password over 256 characters', async () => {
    renderForm()

    await enterPassword('a'.repeat(257))
    await clickContinue()

    expect(await screen.findByText(errorMessages.passwordTooLong)).toBeInTheDocument()
    expect(setupUser).not.toHaveBeenCalled()
  })

  it.each([
    ['leading space', ' password'],
    ['trailing space', 'password '],
    ['embedded space', 'pass word'],
    ['tab', 'pass\tword'],
  ])('rejects a password containing a %s', async (_description, password) => {
    renderForm()

    await enterPassword(password)
    await clickContinue()

    expect(await screen.findByText(errorMessages.passwordWhitespace)).toBeInTheDocument()
    expect(setupUser).not.toHaveBeenCalled()
  })

  it('accepts special characters', async () => {
    renderForm()

    await enterPassword('^$*.[]{}')
    await clickContinue()

    await waitFor(() => {
      expect(setupUser).toHaveBeenCalledOnce()
    })
  })

  it('keeps the validation error until the next submit, which then submits the fixed password', async () => {
    renderForm()

    await enterPassword('short')
    await clickContinue()

    expect(
      await screen.findByText('Password must be at least 8 characters long'),
    ).toBeInTheDocument()

    await enterPassword('fourteen-chars')
    await user.tab()

    expect(screen.getByText('Password must be at least 8 characters long')).toBeInTheDocument()
    expect(setupUser).not.toHaveBeenCalled()

    await clickContinue()

    await waitFor(() => {
      expect(setupUser).toHaveBeenCalledOnce()
    })
  })

  it('submits the setup token and password, then signs in with the new password', async () => {
    renderForm()

    await enterPassword('fourteen-chars')
    await clickContinue()

    await waitFor(() => {
      expect(setupUser).toHaveBeenCalledWith({
        body: {
          newPassword: 'fourteen-chars',
          setupToken,
        },
        credentials: 'include',
      })
      expect(signIn).toHaveBeenCalledWith({ email: workEmail, password: 'fourteen-chars' })
    })
    expect(mockPush).not.toHaveBeenCalled()
  })

  it('disables continue once the password is created', async () => {
    renderForm()

    await enterPassword('fourteen-chars')
    await clickContinue()

    await waitFor(() => {
      expect(screen.getByRole('button', { name: 'Continue' })).toBeDisabled()
    })
    expect(setupUser).toHaveBeenCalledOnce()
  })

  it('redirects to sign in and logs if signing in with the new password fails', async () => {
    const consoleError = vi.spyOn(console, 'error').mockImplementation(() => undefined)
    signIn.mockResolvedValue('Unexpected')
    renderForm()

    await enterPassword('fourteen-chars')
    await clickContinue()

    await waitFor(() => {
      expect(mockPush).toHaveBeenCalledWith(getSignInPageHref({ passwordSet: true }))
    })
    expect(consoleError).toHaveBeenCalledWith('Signing in after setting the password failed', {
      failure: 'Unexpected',
    })
  })

  it('redirects to sign in and logs if signing in with the new password throws', async () => {
    const consoleError = vi.spyOn(console, 'error').mockImplementation(() => undefined)
    const error = new Error('Network error')
    signIn.mockRejectedValue(error)
    renderForm()

    await enterPassword('fourteen-chars')
    await clickContinue()

    await waitFor(() => {
      expect(mockPush).toHaveBeenCalledWith(getSignInPageHref({ passwordSet: true }))
    })
    expect(consoleError).toHaveBeenCalledWith('Signing in after setting the password threw', {
      error,
    })
    expect(
      screen.queryByText('We could not create your password. Try again later.'),
    ).not.toBeInTheDocument()
  })

  it('shows a password error for a 400 response', async () => {
    vi.mocked(setupUser).mockResolvedValue({
      data: undefined,
      error: { status: 400 },
      response: new Response(null, { status: 400 }),
    })
    renderForm()

    await enterPassword('fourteen-chars')
    await clickContinue()

    expect(
      await screen.findByText('The password does not meet the expected standards'),
    ).toBeInTheDocument()
    expect(mockPush).not.toHaveBeenCalled()
  })

  it('shows a setup link error for a 410 response', async () => {
    vi.mocked(setupUser).mockResolvedValue({
      data: undefined,
      error: {
        detail: 'The setup token has expired and can no longer be used.',
        status: 410,
      },
      response: new Response(null, { status: 410 }),
    })
    renderForm()

    await enterPassword('fourteen-chars')
    await clickContinue()

    expect(
      await screen.findByText('The setup token has expired and can no longer be used.'),
    ).toBeInTheDocument()
    expect(mockPush).not.toHaveBeenCalled()
  })

  it('shows a setup link error for a 409 response', async () => {
    vi.mocked(setupUser).mockResolvedValue({
      data: undefined,
      error: {
        detail: 'The setup token has already been consumed and cannot be used again.',
        status: 409,
      },
      response: new Response(null, { status: 409 }),
    })
    renderForm()

    await enterPassword('fourteen-chars')
    await clickContinue()

    expect(
      await screen.findByText(
        'The setup token has already been consumed and cannot be used again.',
      ),
    ).toBeInTheDocument()
    expect(mockPush).not.toHaveBeenCalled()
  })

  it('tells the user to use a newer email or contact support for a 404 response', async () => {
    vi.mocked(setupUser).mockResolvedValue({
      data: undefined,
      error: {
        detail: 'The supplied setup token does not exist.',
        status: 404,
      },
      response: new Response(null, { status: 404 }),
    })
    renderForm()

    await enterPassword('fourteen-chars')
    await clickContinue()

    const alert = await screen.findByRole('alert')
    expect(alert).toHaveTextContent('This link is no longer valid.')
    expect(alert).toHaveTextContent(/If we have sent you a newer email/)
    expect(screen.getByRole('link', { name: supportEmail })).toHaveAttribute(
      'href',
      `mailto:${supportEmail}`,
    )
    expect(screen.queryByText('The supplied setup token does not exist.')).toBeNull()
    expect(mockPush).not.toHaveBeenCalled()
  })

  it.each([
    [410, 'This sign-up link has expired.'],
    [409, 'This sign-up link has already been used.'],
    [500, 'We could not create your password. Try again later.'],
  ] as const)(
    'shows the fallback for a %i response without backend detail',
    async (status, message) => {
      vi.mocked(setupUser).mockResolvedValue({
        data: undefined,
        error: { status },
        response: new Response(null, { status }),
      })
      renderForm()

      await enterPassword('fourteen-chars')
      await clickContinue()

      expect(await screen.findByRole('alert')).toHaveTextContent(message)
      expect(mockPush).not.toHaveBeenCalled()
    },
  )

  it('preserves backend detail for a 500 response', async () => {
    vi.mocked(setupUser).mockResolvedValue({
      data: undefined,
      error: { detail: 'Backend explanation.', status: 500 },
      response: new Response(null, { status: 500 }),
    })
    renderForm()

    await enterPassword('fourteen-chars')
    await clickContinue()

    expect(await screen.findByText('Backend explanation.')).toBeInTheDocument()
    expect(mockPush).not.toHaveBeenCalled()
  })

  it('shows a generic error if password setup fails without a response', async () => {
    vi.mocked(setupUser).mockResolvedValue({
      data: undefined,
      error: { status: 500 },
    })
    renderForm()

    await enterPassword('fourteen-chars')
    await clickContinue()

    expect(
      await screen.findByText('We could not create your password. Try again later.'),
    ).toBeInTheDocument()
    expect(mockPush).not.toHaveBeenCalled()
  })

  it('shows a generic error if password setup fails unexpectedly', async () => {
    vi.mocked(setupUser).mockRejectedValue(new Error('Network error'))
    renderForm()

    await enterPassword('fourteen-chars')
    await clickContinue()

    expect(
      await screen.findByText('We could not create your password. Try again later.'),
    ).toBeInTheDocument()
    expect(mockPush).not.toHaveBeenCalled()
  })
})
