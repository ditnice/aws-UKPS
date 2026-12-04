'use client'

import { NewAuthenticationAlert } from '../../_components/NewAuthenticationAlert'
import { EnterPhoneNumberForm } from '../../_components/sms-mfa-flow/EnterPhoneNumberForm'
import { changeSmsMfaStorage } from '../_lib/changeSmsMfaStorage'

export default function EnterPhoneNumber() {
  return (
    <>
      <NewAuthenticationAlert />
      <EnterPhoneNumberForm
        storage={changeSmsMfaStorage}
        paths={{
          enterPhoneNumber: '/portal/user/me/update-sms-mfa/enter-phone-number',
          checkYourPhone: '/portal/user/me/update-sms-mfa/check-your-phone',
          requestNewCode: '/portal/user/me/update-sms-mfa/request-new-code',
        }}
        copy={{
          heading: 'Change phone number',
          intro:
            'Text messages will be sent to this phone to verify your identity when you sign in. We will send a security code to this number to confirm the change.',
          submitErrorFallback: 'We could not update your phone number. Try again later.',
        }}
      />
    </>
  )
}
