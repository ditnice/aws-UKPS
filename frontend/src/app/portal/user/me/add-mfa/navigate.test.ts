import { describe, expect, it } from 'vitest'

import type { MfaInformationDto } from '@/client/generated'
import { fakeAuthAppSet, fakeSmsSet } from '@/test-utils/mfaInformation'

import { buildAddBackupMfaLink, buildAddBackupTotpMfaHref } from './navigate'

describe('buildAddBackupMfaLink', () => {
  it.each<[string, MfaInformationDto, string | undefined]>([
    [
      'SMS when only an authenticator app is set up',
      { authApp: fakeAuthAppSet(), sms: { $type: 'notEnabled' } },
      '/portal/user/me/add-mfa/sms/enter-phone-number',
    ],
    [
      'TOTP when only SMS is set up',
      { authApp: { $type: 'notEnabled' }, sms: fakeSmsSet() },
      '/portal/user/me/add-mfa/totp',
    ],
    ['nothing when both are set up', { authApp: fakeAuthAppSet(), sms: fakeSmsSet() }, undefined],
  ])('links to %s', (_, mfaInformation, expected) => {
    expect(buildAddBackupMfaLink(mfaInformation)).toBe(expected)
  })
})

describe('buildAddBackupTotpMfaHref', () => {
  it.each([
    [{}, '/portal/user/me/add-mfa/totp'],
    [{ error: 'unknown-outcome' }, '/portal/user/me/add-mfa/totp?error=unknown-outcome'],
    [{ verify: true }, '/portal/user/me/add-mfa/totp?verify=true'],
  ] as const)('builds %o', (params, expected) => {
    expect(buildAddBackupTotpMfaHref(params)).toBe(expected)
  })
})
