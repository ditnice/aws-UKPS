import { beforeEach, describe, expect, it, vi } from 'vitest'

import EnterPhoneNumberLayout from './layout'

const { requireStepUpMock } = vi.hoisted(() => ({ requireStepUpMock: vi.fn() }))
vi.mock('../../confirm-identity/requireStepUp', () => ({ requireStepUp: requireStepUpMock }))

describe('EnterPhoneNumberLayout', () => {
  beforeEach(() => vi.clearAllMocks())

  it('requires a step-up token, returning to this page afterwards', async () => {
    const result = await EnterPhoneNumberLayout({ children: 'page' })

    expect(requireStepUpMock).toHaveBeenCalledWith(
      '/portal/user/me/update-sms-mfa/enter-phone-number',
    )
    expect(result).toBe('page')
  })

  it('does not render the page when the guard redirects', async () => {
    requireStepUpMock.mockRejectedValueOnce(new Error('NEXT_REDIRECT'))

    await expect(EnterPhoneNumberLayout({ children: 'page' })).rejects.toThrow('NEXT_REDIRECT')
  })
})
