import Link from 'next/link'
import { notFound } from 'next/navigation'

import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'

import { createAccountRecoveryHref } from '../../../account-recovery/navigation'
import { getSignInPageHref } from '../../navigation'
import { getSignInMfaChallenge } from '../_components/signInMfaChallenge'

const MfaResetRequested = async () => {
  const challenge = await getSignInMfaChallenge()

  if (!challenge) {
    notFound()
  }

  return (
    <>
      <PageHeader
        heading="Check your email"
        backLink={<BackLink href={getSignInPageHref()}>Back</BackLink>}
      />
      <p>
        If your account is eligible, we have sent an email to <strong>{challenge.username}</strong>{' '}
        with a link to reset your multi-factor authentication.
      </p>
      <p>
        If you cannot find the email, check your spam or junk folder. If you still do not receive
        it, you can <Link href={createAccountRecoveryHref()}>contact the support team</Link> to
        recover your account.
      </p>
    </>
  )
}

export default MfaResetRequested
