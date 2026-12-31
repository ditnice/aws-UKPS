import Link from 'next/link'
import { connection } from 'next/server'

import { PageHeader } from '@/components/PageHeader/PageHeader'
import { getServerEnv } from '@/env/server'

import { getSignInPageHref } from '../../../sign-in/navigation'

const InvalidMfaResetLink = async () => {
  await connection()
  const supportEmail = getServerEnv().QA_SUPPORT_EMAIL

  return (
    <>
      <PageHeader
        preheading="Recover your UK PharmaScan account"
        heading="This link is no longer valid"
      />
      <p>
        The link to reset your multi-factor authentication is invalid or has expired. If we have
        sent you a newer email, use the link in that one.
      </p>
      <p>
        To request a new link, <Link href={getSignInPageHref()}>sign in</Link> and choose to reset
        your multi-factor authentication when asked for a security code.
      </p>
      <p>
        If you still need help, contact the UK PharmaScan support team at{' '}
        <a href={`mailto:${supportEmail}`}>{supportEmail}</a>.
      </p>
    </>
  )
}

export default InvalidMfaResetLink
