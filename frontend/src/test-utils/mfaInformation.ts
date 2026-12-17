import type {
  IAuthAppMfaInformation,
  ISmsMfaInformation,
  MfaInformationDto,
} from '@/client/generated'
import {
  fakeIAuthAppMfaInformationAuthAppMfaInformationSet,
  fakeISmsMfaInformationSmsMfaInformationSet,
} from '@/client/generated/@faker-js/faker.gen'

// The generated fakers type `$type` as optional, so it has to be set explicitly
export const fakeAuthAppSet = () =>
  ({
    ...fakeIAuthAppMfaInformationAuthAppMfaInformationSet(),
    $type: 'set',
  }) satisfies IAuthAppMfaInformation

export const fakeSmsSet = () =>
  ({
    ...fakeISmsMfaInformationSmsMfaInformationSet(),
    $type: 'set',
  }) satisfies ISmsMfaInformation

export const unknownMfaInformation: MfaInformationDto = {
  authApp: { $type: 'unknown' },
  sms: { $type: 'unknown' },
}
