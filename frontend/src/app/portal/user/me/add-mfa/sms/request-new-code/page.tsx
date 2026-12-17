import { RequestNewCodeForm } from '../../../_components/sms-mfa-flow/RequestNewCodeForm'
import { requireSmsMfaStepUp } from '../../../_components/sms-mfa-flow/requireSmsMfaStepUp'

export const dynamic = 'force-dynamic'

const RequestNewCode = async () => {
  await requireSmsMfaStepUp('add')

  return <RequestNewCodeForm flow="add" />
}

export default RequestNewCode
