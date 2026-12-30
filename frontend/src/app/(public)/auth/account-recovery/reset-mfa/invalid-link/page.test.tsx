import { render, screen } from '@testing-library/react'
import { expect, it, vi } from 'vitest'

import { getSignInPageHref } from '../../../sign-in/navigation'

import InvalidMfaResetLink from './page'

const supportEmail = 'support@example.com'

vi.mock('next/server', () => ({ connection: vi.fn() }))
vi.mock('@/env/server', () => ({ getServerEnv: () => ({ QA_SUPPORT_EMAIL: supportEmail }) }))

it('explains how to get a new link or contact support', async () => {
  render(await InvalidMfaResetLink())

  expect(
    screen.getByRole('heading', { level: 1, name: /This link is no longer valid/ }),
  ).toBeInTheDocument()
  expect(screen.getByRole('link', { name: 'sign in' })).toHaveAttribute('href', getSignInPageHref())
  expect(screen.getByRole('link', { name: supportEmail })).toHaveAttribute(
    'href',
    `mailto:${supportEmail}`,
  )
})
