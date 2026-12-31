import { render, screen } from '@testing-library/react'
import { expect, it, vi } from 'vitest'

import { getSignInPageHref } from '../../../sign-in/navigation'

import ResetMfaSuccess from './page'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

it('confirms the reset and links to sign-in', () => {
  render(<ResetMfaSuccess />)

  expect(
    screen.getByRole('heading', { name: 'Multi-factor authentication reset' }),
  ).toBeInTheDocument()
  expect(screen.getByRole('link', { name: 'Sign in to your account' })).toHaveAttribute(
    'href',
    getSignInPageHref(),
  )
})
