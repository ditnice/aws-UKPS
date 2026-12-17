import { Alert } from '@/components/Alert/Alert'
import { BackLinkBrowser } from '@/components/BackLinkBrowser/BackLinkBrowser'
import { PageHeader } from '@/components/PageHeader/PageHeader'

import { ConfirmIdentityForm } from './ConfirmIdentityForm'
import {
  type ConfirmIdentityReason,
  type PageParams,
  parseTypedPageParams,
  reasonParamName,
} from './navigation'

const reasonMessages: Record<ConfirmIdentityReason, string> = {
  expired:
    'Your identity check has expired, so your change was not made. Confirm your identity, then try again.',
  unknownOutcome:
    'Something went wrong and your change may have been partly made. Confirm your identity, then try again to complete it.',
  failed:
    'Something went wrong and your change was not made. Confirm your identity, then try again, and contact support if the problem continues.',
}

const ConfirmIdentityPage = async (pageParams: PageParams) => {
  const { returnTo, reason } = await parseTypedPageParams(pageParams)

  return (
    <>
      {reason && (
        <Alert type="caution" showOnce={reasonParamName}>
          <h3>Confirm your identity again</h3>
          <p>{reasonMessages[reason]}</p>
        </Alert>
      )}
      <PageHeader backLink={<BackLinkBrowser />} heading="Confirm your identity" />
      <ConfirmIdentityForm returnTo={returnTo} />
    </>
  )
}

export default ConfirmIdentityPage
