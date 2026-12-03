import { requireStepUp } from '../../confirm-identity/requireStepUp'
import { buildUpdateUserSmsMfaLink } from '../navigate'

// A layout because the page is a client component, which can't read cookies.
const EnterPhoneNumberLayout = async ({ children }: React.PropsWithChildren) => {
  await requireStepUp(buildUpdateUserSmsMfaLink())
  return children
}

export default EnterPhoneNumberLayout
