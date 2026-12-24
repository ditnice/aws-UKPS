import { render, screen } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'

import { navigationState, notFoundError } from '@/test-utils/nextNavigation'

import { ConfirmIdentityProvider } from './ConfirmIdentityContext'
import ConfirmIdentityPage from './page'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))
vi.mock('./confirmIdentityAction', () => ({ confirmIdentityAction: vi.fn() }))

const renderPage = async (searchParams: Record<string, string>) => {
  navigationState.searchParams = new URLSearchParams(searchParams)
  render(await ConfirmIdentityPage({ searchParams: Promise.resolve(searchParams) }), {
    wrapper: ConfirmIdentityProvider,
  })
}

const againHeading = { name: 'Confirm your identity again' }

describe('ConfirmIdentityPage', () => {
  it('asks for the password', async () => {
    await renderPage({ returnTo: '/portal/protected' })

    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Confirm your identity')
    expect(screen.getByLabelText('Password')).toBeVisible()
    expect(screen.queryByRole('heading', againHeading)).toBeNull()
  })

  it.each([
    ['expired', /your change was not made/],
    ['unknownOutcome', /your change may have been partly made/],
    ['codeNotSent', /could not send a security code to that number/],
  ])('explains why when the reason is %s', async (reason, message) => {
    await renderPage({ returnTo: '/portal/protected', reason })

    expect(screen.getByRole('heading', againHeading)).toBeVisible()
    expect(screen.getByText(message)).toBeVisible()
  })

  it('throws not found without a valid returnTo', async () => {
    await expect(renderPage({})).rejects.toThrow(notFoundError)
  })
})
