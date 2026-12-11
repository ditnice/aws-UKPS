import { describe, expect, it } from 'vitest'

import type { MfaInformationDto } from '@/client/generated'
import {
  fakeAuthAppMfaInformation,
  fakeSmsMfaInformation,
} from '@/client/generated/@faker-js/faker.gen'

import { buildAddBackupMfaLink } from './navigate'

describe('buildAddBackupMfaLink', () => {
  it.each<[string, MfaInformationDto, string | undefined]>([
    [
      'SMS when only an authenticator app is set up',
      { authApp: fakeAuthAppMfaInformation(), sms: null, unknown: false },
      '/portal/user/me/add-mfa/sms/enter-phone-number',
    ],
    [
      'TOTP when only SMS is set up',
      { authApp: null, sms: fakeSmsMfaInformation(), unknown: false },
      '/portal/user/me/add-mfa/totp',
    ],
    [
      'nothing when both are set up',
      { authApp: fakeAuthAppMfaInformation(), sms: fakeSmsMfaInformation(), unknown: false },
      undefined,
    ],
  ])('links to %s', (_, mfaInformation, expected) => {
    expect(buildAddBackupMfaLink(mfaInformation)).toBe(expected)
  })
})
