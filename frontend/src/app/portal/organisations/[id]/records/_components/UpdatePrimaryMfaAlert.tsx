import Link from 'next/link'

import { buildMyDetailsHref } from '@/app/portal/user/me/navigation'
import { Alert } from '@/components/Alert/Alert'
import { clearMfaMethodUsedCookieAction } from '@/lib/auth/clearMfaMethodUsedCookieAction'

export const UpdatePrimaryMfaAlert = () => (
  <Alert type="info" dismissAction={clearMfaMethodUsedCookieAction}>
    <h3>Update your primary authenticator method</h3>
    <p>
      Keep your account secure by updating your authentication device at{' '}
      <Link href={buildMyDetailsHref()}>manage my details</Link>.
    </p>
  </Alert>
)
