import Link from 'next/link'

import { buildMyDetailsHref } from '@/app/portal/user/me/navigation'
import { Alert } from '@/components/Alert/Alert'
import { clearNoPrimaryMfaFlagCookieAction } from '@/lib/auth/clearNoPrimaryMfaFlagCookieAction'

export const SetUpPrimaryMfaAlert = () => (
  <Alert type="info" dismissAction={clearNoPrimaryMfaFlagCookieAction}>
    <h3>Set up your primary authenticator method</h3>
    <p>
      Keep your account secure by setting up your primary authentication device at{' '}
      <Link href={buildMyDetailsHref()}>manage my details</Link>.
    </p>
  </Alert>
)
