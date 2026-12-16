import { render, screen } from '@testing-library/react'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { getSignInMfaChallenge } from './_components/signInMfaChallenge'
import SignInMfa from './page'

// Isolate returnTo prop wiring; MFA interactions are tested with the real form separately.
vi.mock('./_components/SignInMfaForm', () => ({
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

vi.mock('./_components/signInMfaChallenge', () => ({ getSignInMfaChallenge: vi.fn() }))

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
describe('SignInMfa (direct invocation)', () => {
  it('passes a safe returnTo path to the MFA form', async () => {
    render(
      await SignInMfa({
        searchParams: Promise.resolve({
          returnTo: '/portal/organisations/1?tab=users',
        }),
      }),
    )

    expect(
      screen.getByText('MFA form returnTo: /portal/organisations/1?tab=users'),
    ).toBeInTheDocument()
  })

  it('does not pass an unsafe returnTo URL to the MFA form', async () => {
    render(
      await SignInMfa({
        searchParams: Promise.resolve({
          returnTo: 'https://example.com/portal',
        }),
      }),
    )

    expect(screen.getByText('MFA form returnTo: none')).toBeInTheDocument()
  })

  it('passes the username and session from the challenge cookie to the MFA form', async () => {
    render(await SignInMfa({ searchParams: Promise.resolve({}) }))

    expect(
      screen.getByText('MFA form challenge: name@example.com test-session'),
    ).toBeInTheDocument()
  })

  it('is not found without the challenge cookie', async () => {
    vi.mocked(getSignInMfaChallenge).mockResolvedValue(null)

    await expect(SignInMfa({ searchParams: Promise.resolve({}) })).rejects.toThrow('NEXT_NOT_FOUND')
  })
})
