import { render, screen } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'

import { redirect } from '@/test-utils/nextNavigation'

import { createInvalidMfaResetLinkHref } from './invalid-link/navigation'
import ResetMfa from './page'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))
vi.mock('./resetMfaAction', () => ({ resetMfaAction: vi.fn() }))

describe('ResetMfa', () => {
  it('shows the form with the token from the link', async () => {
    const { container } = render(
      await ResetMfa({ searchParams: Promise.resolve({ token: 'test-token' }) }),
    )

    expect(
      screen.getByRole('heading', { level: 1, name: /Reset your multi-factor authentication/ }),
    ).toBeInTheDocument()
    expect(container.querySelector('input[name="token"]')).toHaveValue('test-token')
  })

  it('redirects to the invalid link page without a token', async () => {
    await expect(ResetMfa({ searchParams: Promise.resolve({}) })).rejects.toThrow('NEXT_REDIRECT')

    expect(redirect).toHaveBeenCalledExactlyOnceWith(createInvalidMfaResetLinkHref())
  })
})
