import { render, screen } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'

import { navigationState } from '@/test-utils/nextNavigation'

import { getSignInPageHref } from '../sign-in/navigations'

import { searchParamNames } from './navigation'
import AccountRecovery from './page'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))
vi.mock('next/server', () => ({
  connection: vi.fn(),
}))

const supportEmail = 'support@example.com'
vi.mock('@/env/server', () => ({ getServerEnv: () => ({ QA_SUPPORT_EMAIL: supportEmail }) }))

const renderWith = async (search: Record<string, string> = {}) => {
  navigationState.searchParams = new URLSearchParams(search)
  render(await AccountRecovery({ searchParams: Promise.resolve(search) }))
}

const bannerName = 'We could not send a new link'

describe('AccountRecovery', () => {
  it('explains how to get help recovering an account', async () => {
    await renderWith()

    expect(screen.getByText('Recover your UK PharmaScan account')).toBeInTheDocument()
    expect(
      screen.getByText(
        'If you cannot recover your account, contact the UK PharmaScan support team for assistance. For example, you do not know both the email address or password you use to sign in.',
      ),
    ).toBeInTheDocument()
  })

  it('provides a mailto link to the support team', async () => {
    await renderWith()

    expect(screen.getByRole('link', { name: supportEmail })).toHaveAttribute(
      'href',
      `mailto:${supportEmail}`,
    )
  })

  it('links back to sign-in', async () => {
    await renderWith()

    expect(screen.getByRole('link', { name: 'Back' })).toHaveAttribute('href', getSignInPageHref())
  })

  it('shows the password reset limit banner above the heading when the limit was exceeded', async () => {
    await renderWith({ [searchParamNames.numberOfPasswordResetRequestsExceeded]: 'true' })

    const banner = screen.getByRole('heading', { level: 3, name: bannerName })
    const heading = screen.getByRole('heading', {
      level: 1,
      name: /Contact the support team to recover your account/,
    })

    expect(banner.compareDocumentPosition(heading)).toBe(Node.DOCUMENT_POSITION_FOLLOWING)
    expect(
      screen.getByText('You have requested too many links in a short time.'),
    ).toBeInTheDocument()
  })

  it('does not show the password reset limit banner by default', async () => {
    await renderWith()

    expect(screen.queryByRole('heading', { name: bannerName })).not.toBeInTheDocument()
  })
})
