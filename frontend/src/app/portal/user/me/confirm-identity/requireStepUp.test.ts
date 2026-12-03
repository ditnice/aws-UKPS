import { beforeEach, describe, expect, it, vi } from 'vitest'

import { hasStepUpToken } from '@/lib/auth/step-up/stepUpToken'

import { requireStepUp } from './requireStepUp'

vi.mock('server-only', () => ({}))
vi.mock('@/lib/auth/step-up/stepUpToken', () => ({ hasStepUpToken: vi.fn() }))
vi.mock('next/navigation', () => ({
  redirect: vi.fn((url: string) => {
    throw new Error(`NEXT_REDIRECT:${url}`)
  }),
}))

describe('requireStepUp', () => {
  beforeEach(() => vi.clearAllMocks())

  it('does nothing when the user has a step-up token', async () => {
    vi.mocked(hasStepUpToken).mockResolvedValue(true)

    await expect(requireStepUp('/portal/user/me/update-mfa')).resolves.toBeUndefined()
  })

  it('redirects to confirm the user’s identity, then back, when there is no token', async () => {
    vi.mocked(hasStepUpToken).mockResolvedValue(false)

    await expect(requireStepUp('/portal/user/me/update-mfa')).rejects.toThrow(
      'NEXT_REDIRECT:/portal/user/me/confirm-identity?returnTo=%2Fportal%2Fuser%2Fme%2Fupdate-mfa',
    )
  })
})
