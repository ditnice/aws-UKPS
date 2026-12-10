import { render, screen } from '@testing-library/react'
import { beforeEach, describe, expect, it, vi } from 'vitest'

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

vi.mock('next/navigation', () => ({
  notFound: vi.fn(() => {
    throw new Error('NEXT_NOT_FOUND')
  }),
}))

beforeEach(() => {
  vi.mocked(getSignInMfaChallenge).mockResolvedValue({
    username: 'name@example.com',
    session: 'test-session',
  })
})

// Direct invocation checks the returned synchronous tree, not Next.js rendering or hydration.
describe('SignInSmsMfa (direct invocation)', () => {
  it('asks the user to check their phone', async () => {
    render(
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
    render(
      await SignInSmsMfa({
        searchParams: Promise.resolve({
          returnTo: 'https://example.com/portal',
        }),
      }),
    )

    expect(screen.getByText('MFA form returnTo: none')).toBeInTheDocument()
  })

  it('passes the username and session from the challenge cookie to the MFA form', async () => {
    render(await SignInSmsMfa({ searchParams: Promise.resolve({}) }))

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

    render(await SignInSmsMfa({ searchParams: Promise.resolve({ returnTo: '/portal/records/1' }) }))

    expect(screen.getByRole('link', { name: 'Use authenticator device instead' })).toHaveAttribute(
      'href',
      '/auth/sign-in?returnTo=%2Fportal%2Frecords%2F1&mfaPreference=AuthenticatorApp',
    )
  })

  it('does not show the authenticator back link when the authenticator is unavailable', async () => {
    render(await SignInSmsMfa({ searchParams: Promise.resolve({}) }))

    expect(screen.queryByRole('link', { name: 'Use authenticator device instead' })).toBeNull()
  })

  it('is not found without the challenge cookie', async () => {
    vi.mocked(getSignInMfaChallenge).mockResolvedValue(null)

    await expect(SignInSmsMfa({ searchParams: Promise.resolve({}) })).rejects.toThrow(
      'NEXT_NOT_FOUND',
    )
  })
})
