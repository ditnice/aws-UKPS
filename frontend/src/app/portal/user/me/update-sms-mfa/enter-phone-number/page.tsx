import { requireStepUp } from '@/lib/auth/step-up/stepUpToken'

import { NewAuthenticationAlert } from '../../_components/NewAuthenticationAlert'
import { EnterPhoneNumberForm } from '../../_components/sms-mfa-flow/EnterPhoneNumberForm'
import { buildUpdateUserSmsMfaLink } from '../navigate'

const EnterPhoneNumber = async () => {
  await requireStepUp({ returnTo: buildUpdateUserSmsMfaLink() })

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

export default EnterPhoneNumber
