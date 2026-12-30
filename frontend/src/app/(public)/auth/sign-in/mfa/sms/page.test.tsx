import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { PasswordProvider } from '@/app/(public)/auth/_lib/PasswordContext'
import { login } from '@/client/generated'
import { router } from '@/test-utils/nextNavigation'

import { getSignInMfaChallenge } from '../_components/signInMfaChallenge'

import SignInSmsMfa from './page'

// Isolate page wiring; MFA interactions are tested with the real form separately.
vi.mock('../_components/SignInMfaForm', () => ({
  SignInMfaForm: ({
    returnTo,
    username,
    session,
  }: {
    returnTo?: string
    username: string
    session: string
  }) => (
    <div>
      <div>MFA form returnTo: {returnTo ?? 'none'}</div>
      <div>
        MFA form challenge: {username} {session}
      </div>
    </div>
  ),
}))

vi.mock('../_components/signInMfaChallenge', () => ({ getSignInMfaChallenge: vi.fn() }))

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

vi.mock('@/client/generated', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/client/generated')>()),
  login: vi.fn(),
}))

vi.mock('../_components/setSignInMfaChallengeAction', () => ({
  setSignInMfaChallengeAction: vi.fn(),
}))

let user: ReturnType<typeof userEvent.setup>

beforeEach(() => {
  user = userEvent.setup()
  vi.mocked(getSignInMfaChallenge).mockResolvedValue({
    username: 'name@example.com',
    session: 'test-session',
  })
  vi.mocked(login).mockReset()
  router.push.mockReset()
})

// The back link reuses the password from PasswordContext, so render wrapped in a provider.
const renderPage = (page: React.ReactElement, initialPassword?: string) =>
  render(<PasswordProvider initialPassword={initialPassword}>{page}</PasswordProvider>)

// Direct invocation checks the returned synchronous tree, not Next.js rendering or hydration.
describe('SignInSmsMfa (direct invocation)', () => {
  it('asks the user to check their phone', async () => {
    renderPage(
      await SignInSmsMfa({
        searchParams: Promise.resolve({}),
      }),
    )

    expect(screen.getByRole('heading', { name: 'Check your phone' })).toBeInTheDocument()
    expect(
      screen.getByText('We have sent you a text message with a security code.'),
    ).toBeInTheDocument()
  })

  it('does not pass an unsafe returnTo URL to the MFA form', async () => {
    renderPage(
      await SignInSmsMfa({
        searchParams: Promise.resolve({
          returnTo: 'https://example.com/portal',
        }),
      }),
    )

    expect(screen.getByText('MFA form returnTo: none')).toBeInTheDocument()
  })

  it('passes the username and session from the challenge cookie to the MFA form', async () => {
    renderPage(await SignInSmsMfa({ searchParams: Promise.resolve({}) }))

    expect(
      screen.getByText('MFA form challenge: name@example.com test-session'),
    ).toBeInTheDocument()
  })

  it('links back to authenticator sign-in when the authenticator is available', async () => {
    vi.mocked(getSignInMfaChallenge).mockResolvedValue({
      username: 'name@example.com',
      session: 'test-session',
      alternativeAvailableMethods: ['AuthenticatorApp'],
    })

    renderPage(
      await SignInSmsMfa({ searchParams: Promise.resolve({ returnTo: '/portal/records/1' }) }),
    )

    expect(screen.getByRole('link', { name: 'Back' })).toHaveAttribute(
      'href',
      '/auth/sign-in?returnTo=%2Fportal%2Frecords%2F1&mfaPreference=AuthenticatorApp',
    )
  })

  it('does not show the back link when the authenticator is unavailable', async () => {
    renderPage(await SignInSmsMfa({ searchParams: Promise.resolve({}) }))

    expect(screen.queryByRole('link', { name: 'Back' })).toBeNull()
  })

  it('switches back to authenticator without asking for credentials again when password is in memory', async () => {
    vi.mocked(login).mockResolvedValue({
      error: {
        challengeType: 'MultiFactorAuthenticationRequired',
        authenticationSession: 'new-auth-session',
        alternativeMfaMethods: [
          { $type: 'MfaMethod', method: 'AuthenticatorApp' },
          { $type: 'MfaMethod', method: 'Sms' },
        ],
        status: 401,
      },
      data: undefined,
    } as unknown as Awaited<ReturnType<typeof login>>)

    vi.mocked(getSignInMfaChallenge).mockResolvedValue({
      username: 'name@example.com',
      session: 'test-session',
      alternativeAvailableMethods: ['AuthenticatorApp'],
    })

    renderPage(
      await SignInSmsMfa({
        searchParams: Promise.resolve({ returnTo: '/portal/records/1' }),
      }),
      'Password1!',
    )

    await user.click(screen.getByRole('link', { name: 'Back' }))

    expect(login).toHaveBeenCalledWith({
      body: {
        username: 'name@example.com',
        password: 'Password1!',
        preference: 'AuthenticatorApp',
      },
      credentials: 'include',
    })
    await waitFor(() =>
      expect(router.push).toHaveBeenCalledWith(
        '/auth/sign-in/mfa?returnTo=%2Fportal%2Frecords%2F1',
      ),
    )
  })

  it('falls back to sign-in when switching back without a stored password', async () => {
    vi.mocked(getSignInMfaChallenge).mockResolvedValue({
      username: 'name@example.com',
      session: 'test-session',
      alternativeAvailableMethods: ['AuthenticatorApp'],
    })

    renderPage(
      await SignInSmsMfa({
        searchParams: Promise.resolve({ returnTo: '/portal/records/1' }),
      }),
    )

    const link = screen.getByRole('link', { name: 'Back' })
    expect(link).toHaveAttribute(
      'href',
      '/auth/sign-in?returnTo=%2Fportal%2Frecords%2F1&mfaPreference=AuthenticatorApp',
    )
    expect(login).not.toHaveBeenCalled()
  })

  it('is not found without the challenge cookie', async () => {
    vi.mocked(getSignInMfaChallenge).mockResolvedValue(null)

    await expect(SignInSmsMfa({ searchParams: Promise.resolve({}) })).rejects.toThrow(
      'NEXT_NOT_FOUND',
    )
  })
})
