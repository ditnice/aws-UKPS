'use client'

import { EnterPhoneNumberForm } from '../../../_components/sms-mfa-flow/EnterPhoneNumberForm'
import { addSmsMfaStorage } from '../_lib/addSmsMfaStorage'

export default function EnterPhoneNumber() {
  return (
    <EnterPhoneNumberForm
      storage={addSmsMfaStorage}
      paths={{
        enterPhoneNumber: '/portal/user/me/add-mfa/sms/enter-phone-number',
        checkYourPhone: '/portal/user/me/add-mfa/sms/check-your-phone',
        requestNewCode: '/portal/user/me/add-mfa/sms/request-new-code',
      }}
      copy={{
        heading: 'Enter your phone number',
        intro:
          'Text messages will be sent to this phone to verify your identity when you sign in. We will send a security code to this number to set up your authentication method. This is a normal part of keeping your account secure.',
        submitErrorFallback: 'We could not send a security code. Try again later.',
      }}
    />
  )
}
