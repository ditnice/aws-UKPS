import { render, screen } from '@testing-library/react'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import Page from './page'

vi.mock('server-only', () => ({}))

const { getStepUpChallengeMock } = vi.hoisted(() => ({ getStepUpChallengeMock: vi.fn() }))

vi.mock('./challenge', () => ({ getStepUpChallenge: getStepUpChallengeMock }))
vi.mock('next/navigation', () => ({
  redirect: (url: string) => {
    throw new Error(`NEXT_REDIRECT:${url}`)
  },
}))
vi.mock('./PasswordForm', () => ({
  default: ({ returnTo }: { returnTo: string }) => (
    <div data-testid="password-form" data-return-to={returnTo} />
  ),
}))
vi.mock('./CodeForm', () => ({
  default: ({ label, returnTo }: { label: string; returnTo: string }) => (
    <div data-testid="code-form" data-label={label} data-return-to={returnTo} />
  ),
}))

type SearchParams = { returnTo?: string; step?: string }
const renderPage = async (searchParams: SearchParams) =>
  render(await Page({ searchParams: Promise.resolve(searchParams) }))

describe('Confirm identity page', () => {
  beforeEach(() => vi.clearAllMocks())

  it('asks for the password first', async () => {
    await renderPage({ returnTo: '/portal/user/me/update-mfa' })

    expect(screen.getByRole('heading', { name: 'Confirm it’s you' })).toBeInTheDocument()
    expect(screen.getByTestId('password-form')).toHaveAttribute(
      'data-return-to',
      '/portal/user/me/update-mfa',
    )
    expect(screen.queryByTestId('code-form')).not.toBeInTheDocument()
  })

  it('returns to My details when returnTo is not a path on this site', async () => {
    await renderPage({ returnTo: 'https://evil.example' })

    expect(screen.getByTestId('password-form')).toHaveAttribute('data-return-to', '/portal/user/me')
  })

  it('asks for the text message code for an SMS challenge', async () => {
    getStepUpChallengeMock.mockResolvedValue({
      authenticationSession: 's',
      challengeType: 'SmsMultiFactorAuthenticationRequired',
    })

    await renderPage({ step: 'code', returnTo: '/portal/x' })

    expect(screen.getByText(/sent a text message/)).toBeInTheDocument()
    expect(screen.getByTestId('code-form')).toHaveAttribute('data-label', 'Security code')
    expect(screen.getByRole('link', { name: /Start again/ })).toHaveAttribute(
      'href',
      '/portal/user/me/confirm-identity?returnTo=%2Fportal%2Fx',
    )
  })

  it('asks for the authenticator app code for an app challenge', async () => {
    getStepUpChallengeMock.mockResolvedValue({
      authenticationSession: 's',
      challengeType: 'MultiFactorAuthenticationRequired',
    })

    await renderPage({ step: 'code', returnTo: '/portal/x' })

    expect(screen.getByText(/authenticator app/)).toBeInTheDocument()
    expect(screen.getByTestId('code-form')).toHaveAttribute('data-label', 'Authentication code')
  })

  it('goes back to the password step when there is no challenge', async () => {
    getStepUpChallengeMock.mockResolvedValue(null)

    await expect(renderPage({ step: 'code', returnTo: '/portal/x' })).rejects.toThrow(
      'NEXT_REDIRECT:/portal/user/me/confirm-identity?returnTo=%2Fportal%2Fx',
    )
  })
})
