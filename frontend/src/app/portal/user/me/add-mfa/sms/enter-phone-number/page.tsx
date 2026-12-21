import { EnterPhoneNumberForm } from '../../../_components/sms-mfa-flow/EnterPhoneNumberForm'
import { requireSmsMfaStepUp } from '../../../_components/sms-mfa-flow/requireSmsMfaStepUp'

export const dynamic = 'force-dynamic'

const EnterPhoneNumber = async () => {
  await requireSmsMfaStepUp('add')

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
