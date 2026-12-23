import { render, screen } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'

import SignUpSetPassword from './page'

// Isolate setup-token prop wiring; password interactions use the real form in its tests.
vi.mock('./_components/SignUpSetPasswordForm', () => ({
  SignUpSetPasswordForm: ({
    setupToken,
    supportEmail,
  }: {
    setupToken: string
    supportEmail: string
  }) => (
    <div>
      Set password form for {setupToken} with {supportEmail}
    </div>
  ),
}))
vi.mock('@/env/server', () => ({
  getServerEnv: () => ({ QA_SUPPORT_EMAIL: 'support@example.com' }),
}))
// Direct invocation checks the returned synchronous tree, not Next.js rendering or hydration.
describe('SignUpSetPassword (direct invocation)', () => {
  it('renders an error if the setup token is missing', async () => {
    render(await SignUpSetPassword({ searchParams: Promise.resolve({}) }))

    expect(screen.getByText('There is a problem with your sign-up link')).toBeInTheDocument()
    expect(screen.getByText('This sign-up link is missing a setup token.')).toBeInTheDocument()
  })

  it('passes the setup token and support email to the form', async () => {
    render(
      await SignUpSetPassword({
        searchParams: Promise.resolve({ setupToken: 'test-setup-token' }),
      }),
    )

    expect(screen.getByText('Create a password')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Back' }).getAttribute('href')).toBe(
      '/auth/sign-up/terms-and-conditions?setupToken=test-setup-token',
    )
    expect(
      screen.getByText('Set password form for test-setup-token with support@example.com'),
    ).toBeInTheDocument()
  })
})
