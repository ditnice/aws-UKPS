import { describe, expect, it, vi } from 'vitest'

import { buildSignInHref } from '@/lib/auth/routing'
import { refreshSession } from '@/lib/auth/sessionRefresh'

import { renewSessionForAction } from './renewSessionForAction'

vi.mock('@/lib/auth/sessionRefresh', () => ({ refreshSession: vi.fn() }))

const router = { replace: vi.fn() }
const returnTo = '/portal/user/me/update-sms-mfa/check-your-phone'

describe('renewSessionForAction', () => {
  it('allows the action once the session is renewed', async () => {
    vi.mocked(refreshSession).mockResolvedValue('renewed')

    await expect(renewSessionForAction({ router, returnTo })).resolves.toBe(true)

    expect(router.replace).not.toHaveBeenCalled()
  })

  it('sends the user to sign in when the session has ended', async () => {
    vi.mocked(refreshSession).mockResolvedValue('expired')

    await expect(renewSessionForAction({ router, returnTo })).resolves.toBe(false)

    expect(router.replace).toHaveBeenCalledExactlyOnceWith(buildSignInHref(returnTo))
  })

  it.each(['csrfFailed', 'unavailable'] as const)('stops the action when %s', async (outcome) => {
    vi.mocked(refreshSession).mockResolvedValue(outcome)

    await expect(renewSessionForAction({ router, returnTo })).resolves.toBe(false)

    expect(router.replace).not.toHaveBeenCalled()
  })
})
