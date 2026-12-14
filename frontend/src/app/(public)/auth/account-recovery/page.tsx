import { connection } from 'next/server'

import { Alert } from '@/components/Alert/Alert'
import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import { getServerEnv } from '@/env/server'

import { getSignInPageHref } from '../sign-in/navigations'

import { PageParams, parseAccountRecoveryArgs, searchParamNames } from './navigation'

const AccountRecovery = async (pageParams: PageParams) => {
  await connection()
  const supportEmail = getServerEnv().QA_SUPPORT_EMAIL
  const { numberOfPasswordResetRequestsExceeded } = await parseAccountRecoveryArgs(pageParams)

  return (
    <>
      {numberOfPasswordResetRequestsExceeded && (
        <Alert
          title="We could not send a new link"
          type="error"
          showOnce={searchParamNames.numberOfPasswordResetRequestsExceeded}
        >
          <h3>We could not send a new link</h3>
          <p>You have requested too many links in a short time.</p>
          <p>
            You must wait to request a new link. You can also contact the support team to recover
            your account.
          </p>
        </Alert>
      )}
      <PageHeader
        backLink={<BackLink href={getSignInPageHref()}>Back</BackLink>}
        preheading="Recover your UK PharmaScan account"
        heading="Contact the support team to recover your account"
      />
      <p>
        If you cannot recover your account, contact the UK PharmaScan support team for assistance.
        For example, you do not know both the email address or password you use to sign in.
      </p>
      <p>
        You can contact the support team by email{' '}
        <a href={`mailto:${supportEmail}`}>{supportEmail}</a>.
      </p>
    </>
  )
}

export default AccountRecovery
