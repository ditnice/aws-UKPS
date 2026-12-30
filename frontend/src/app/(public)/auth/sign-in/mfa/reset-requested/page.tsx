import { notFound } from 'next/navigation'

import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'

import { getSignInPageHref } from '../../navigation'
import { getSignInMfaChallenge } from '../_components/signInMfaChallenge'

import { ResendMfaResetSection } from './ResendMfaResetSection'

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
      <ResendMfaResetSection email={challenge.username} />
    </>
  )
}

export default MfaResetRequested
