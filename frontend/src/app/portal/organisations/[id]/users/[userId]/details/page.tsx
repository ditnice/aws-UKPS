import Link from 'next/link'

import { getConfirmIdentityPageHref } from '@/app/portal/confirm-identity/navigation'
import { Alert } from '@/components/Alert/Alert'
import { BackLinkBrowser } from '@/components/BackLinkBrowser/BackLinkBrowser'
import { Button } from '@/components/Button/Button'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import { ErrorState } from '@/components/Placeholder/ErrorState'
import { errorMessages } from '@/lib/form/errorMessages'
import { UserAuthenticationDetails } from '@/lib/users/UserAuthenticationDetails'
import { UserDetails } from '@/lib/users/UserDetails'

import { buildConfirmResetUsersMfaHref } from '../mfa-reset/navigations'

import { getUser } from './dataRetrieval'
import { PageParams, parseTypedParams, searchParamNames } from './navigation'

const Page = async (params: PageParams) => {
  const { userId, organisationId, updated, requestedNewEmail, mfaReset } =
    await parseTypedParams(params)
  const { user, error, viewingCurrentUser } = await getUser(organisationId, userId)
  const hasMfaSetUp = user?.mfaMethod === 'Sms' || user?.mfaMethod === 'AuthenticatorApp'

  return (
    <>
      {updated && (
        <Alert type="success" showOnce={searchParamNames.updated}>
          <h3>User details changed successfully</h3>
          <p>The user&rsquo;s details have been updated.</p>
        </Alert>
      )}
      {requestedNewEmail && (
        <Alert type="success" showOnce={searchParamNames.requestedNewEmail}>
          <h3>Email update requested</h3>
          <p>
            We&rsquo;ve sent a verification email to the user&rsquo;s new address. They need to use
            the link in the email to verify it. Their email address won&rsquo;t change until they
            verify it and log in with it.
          </p>
        </Alert>
      )}
      {mfaReset === 'emailSent' && (
        <Alert type="success" showOnce={searchParamNames.mfaReset}>
          <h3>Multi-factor authentication reset</h3>
          <p>
            We&rsquo;ve emailed the user to let them know. They&rsquo;ll need to set up a new
            authenticator when they next sign in.
          </p>
        </Alert>
      )}
      {mfaReset === 'emailNotSent' && (
        <Alert type="caution" showOnce={searchParamNames.mfaReset}>
          <h3>Multi-factor authentication reset, but we couldn&rsquo;t email the user</h3>
          <p>
            The reset was successful, but we couldn&rsquo;t send the user an email about it. Let
            them know they&rsquo;ll need to set up a new authenticator when they next sign in.
          </p>
        </Alert>
      )}
      {mfaReset === 'noSignInAccount' && (
        <Alert type="caution" showOnce={searchParamNames.mfaReset}>
          <h3>Multi-factor authentication not reset</h3>
          <p>
            This user doesn&rsquo;t have a sign-in account, so there was no authenticator to reset.
            Any sessions they had open have been ended.
          </p>
        </Alert>
      )}
      <PageHeader backLink={<BackLinkBrowser />} heading="Manage details" />
      {!user || error ? (
        <ErrorState>{errorMessages.failedToRetrieveUser}</ErrorState>
      ) : (
        <>
          <UserAuthenticationDetails currentUser={user} />
          {!viewingCurrentUser && hasMfaSetUp && (
            <Button
              elementType={Link}
              href={getConfirmIdentityPageHref({
                returnTo: buildConfirmResetUsersMfaHref({ organisationId, userId }),
              })}
              variant="primary"
            >
              Reset authenticator
            </Button>
          )}
          <UserDetails user={user} />
        </>
      )}
    </>
  )
}

export default Page
