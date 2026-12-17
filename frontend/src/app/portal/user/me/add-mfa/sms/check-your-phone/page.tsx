import { CheckYourPhoneForm } from '../../../_components/sms-mfa-flow/CheckYourPhoneForm'
import { requireSmsMfaStepUp } from '../../../_components/sms-mfa-flow/requireSmsMfaStepUp'

export const dynamic = 'force-dynamic'

const CheckYourPhone = async () => {
  await requireSmsMfaStepUp('add')

  return <CheckYourPhoneForm flow="add" />
}

export default CheckYourPhone
