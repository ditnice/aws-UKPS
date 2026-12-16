import { requireStepUp } from '@/lib/auth/step-up/stepUpToken'

import { EnterPhoneNumberForm } from '../../../_components/sms-mfa-flow/EnterPhoneNumberForm'
import { addBackupSmsMfaHref } from '../../navigate'

const EnterPhoneNumber = async () => {
  await requireStepUp({ returnTo: addBackupSmsMfaHref })

  return (
    <EnterPhoneNumberForm
      flow="add"
      copy={{
        heading: 'Enter your phone number',
        intro:
          'Text messages will be sent to this phone to verify your identity when you sign in. We will send a security code to this number to set up your authentication method. This is a normal part of keeping your account secure.',
        submitErrorFallback: 'We could not send a security code. Try again later.',
      }}
    />
  )
}

export default EnterPhoneNumber
