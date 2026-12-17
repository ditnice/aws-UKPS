'use client'

import { NewAuthenticationAlert } from '../../_components/NewAuthenticationAlert'
import { EnterPhoneNumberForm } from '../../_components/sms-mfa-flow/EnterPhoneNumberForm'

export default function EnterPhoneNumber() {
  return (
    <>
      <NewAuthenticationAlert />
      <EnterPhoneNumberForm
        flow="update"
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
