import { startSmsMfaFlow } from '../../_components/sms-mfa-flow/requireSmsMfaStepUp'

export const dynamic = 'force-dynamic'

const AddSmsMfa = () => startSmsMfaFlow('add')

export default AddSmsMfa
