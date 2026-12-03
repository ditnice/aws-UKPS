import { render, screen } from '@testing-library/react'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { getSignInMfaChallenge } from '../../_components/signInMfaChallenge'

import SignInSmsMfaRequestNewCode from './page'

// Isolate page wiring; the form is tested separately.
vi.mock('../../_components/RequestNewCodeForm', () => ({
  RequestNewCodeForm: ({ username, returnTo }: { username: string; returnTo?: string }) => (
    <div>
      Request new code form: {username} {returnTo ?? 'none'}
    </div>
  ),
}))

vi.mock('../../_components/signInMfaChallenge', () => ({ getSignInMfaChallenge: vi.fn() }))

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
describe('SignInSmsMfaRequestNewCode (direct invocation)', () => {
  it('passes the username from the challenge cookie and a safe returnTo to the form', async () => {
    render(
      await SignInSmsMfaRequestNewCode({
        searchParams: Promise.resolve({ returnTo: '/portal/records/1' }),
      }),
    )

    expect(
      screen.getByText('Request new code form: name@example.com /portal/records/1'),
    ).toBeInTheDocument()
  })

  it('does not pass an unsafe returnTo URL to the form', async () => {
    render(
      await SignInSmsMfaRequestNewCode({
        searchParams: Promise.resolve({ returnTo: 'https://example.com/portal' }),
      }),
    )

    expect(screen.getByText('Request new code form: name@example.com none')).toBeInTheDocument()
  })

  it('is not found without the challenge cookie', async () => {
    vi.mocked(getSignInMfaChallenge).mockResolvedValue(null)

    await expect(SignInSmsMfaRequestNewCode({ searchParams: Promise.resolve({}) })).rejects.toThrow(
      'NEXT_NOT_FOUND',
    )
  })
})
