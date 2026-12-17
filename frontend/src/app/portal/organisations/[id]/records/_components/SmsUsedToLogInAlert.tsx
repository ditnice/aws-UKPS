import Link from 'next/link'

import { buildMyDetailsHref } from '@/app/portal/user/me/navigation'
import { Alert } from '@/components/Alert/Alert'
import { clearMfaMethodUsedCookieAction } from '@/lib/auth/clearMfaMethodUsedCookieAction'

export const SmsUsedToLogInAlert = () => (
  <Alert type="info" dismissAction={clearMfaMethodUsedCookieAction}>
    <h3>Update your authentication device</h3>
    <p>
      You signed in using SMS. Keep your account secure by updating your authentication device at{' '}
      <Link href={buildMyDetailsHref()}>manage my details</Link>.
    </p>
  </Alert>
)
