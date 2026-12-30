import { expect, it } from 'vitest'

import { buildMfaResetRequestedHref } from './navigation'

it('builds the MFA reset requested path', () => {
  expect(buildMfaResetRequestedHref()).toBe('/auth/sign-in/mfa/reset-requested')
})
