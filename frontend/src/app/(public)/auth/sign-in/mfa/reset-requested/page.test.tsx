import { render, screen } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'

import { createAccountRecoveryHref } from '../../../account-recovery/navigation'
import { getSignInPageHref } from '../../navigation'
import { getSignInMfaChallenge } from '../_components/signInMfaChallenge'

import MfaResetRequested from './page'

vi.mock('../_components/signInMfaChallenge', () => ({ getSignInMfaChallenge: vi.fn() }))
vi.mock('./resendMfaResetAction', () => ({ resendMfaResetAction: vi.fn() }))
vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

describe('MfaResetRequested', () => {
  it('tells the user to check their email', async () => {
    vi.mocked(getSignInMfaChallenge).mockResolvedValue({
      username: 'name@example.com',
      session: 'test-session',
    })

    render(await MfaResetRequested())

    expect(screen.getByRole('heading', { name: 'Check your email' })).toBeInTheDocument()
    expect(screen.getByText(/name@example\.com/)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Back' })).toHaveAttribute('href', getSignInPageHref())
    expect(screen.getByRole('link', { name: 'contact the support team' })).toHaveAttribute(
      'href',
      createAccountRecoveryHref(),
    )
  })

  it('is not found without the challenge cookie', async () => {
    vi.mocked(getSignInMfaChallenge).mockResolvedValue(null)

    await expect(MfaResetRequested()).rejects.toThrow('NEXT_NOT_FOUND')
  })
})
