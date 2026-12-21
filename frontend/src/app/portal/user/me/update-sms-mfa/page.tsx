import { startSmsMfaFlow } from '../_components/sms-mfa-flow/requireSmsMfaStepUp'

export const dynamic = 'force-dynamic'

const UpdateSmsMfa = () => startSmsMfaFlow('update')

export default UpdateSmsMfa
