import Link from 'next/link'

import { getConfirmIdentityPageHref } from '@/app/portal/confirm-identity/navigation'
import { getUsersMe } from '@/client/generated/sdk.gen'
import { createServerApiClient } from '@/client/server-api'
import { Alert } from '@/components/Alert/Alert'
import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import { ErrorState } from '@/components/Placeholder/ErrorState'
import { errorMessages } from '@/lib/form/errorMessages'
import { UserAuthenticationDetails } from '@/lib/users/UserAuthenticationDetails'
import { UserDetails } from '@/lib/users/UserDetails'

import { buildAddBackupMfaLink } from './add-mfa/navigation'
import { buildChangePasswordHref } from './change-password/navigation'
import { buildMyDetailsHref, parseTypedParamsFromSearchParams, SearchParams } from './navigation'
import { buildUpdateUserMfaLink } from './update-mfa/navigation'
import { buildUpdateUserSmsMfaLink } from './update-sms-mfa/navigation'

export const dynamic = 'force-dynamic'

const mfaUpdatedMessages = {
  primary: 'Your authentication device has been updated.',
  secondary: 'Your SMS authenticator has been updated.',
} as const

export default async function Me({ searchParams }: { searchParams: Promise<SearchParams> }) {
  const { updated, requestedNewEmail, mfaUpdated } = parseTypedParamsFromSearchParams(
    await searchParams,
  )
  const apiClient = await createServerApiClient()
  const { data: me, error } = await getUsersMe({
    client: apiClient,
  })

  const smsLink = getConfirmIdentityPageHref({ returnTo: buildUpdateUserSmsMfaLink() })
  const authAppLink = getConfirmIdentityPageHref({ returnTo: buildUpdateUserMfaLink() })
  const changePasswordHref = buildChangePasswordHref()
  const confirmIdentityHref = getConfirmIdentityPageHref({ returnTo: changePasswordHref })

  return (
    <>
      {updated && (
        <Alert type="success" showOnce="updated">
          <h3>Details changed successfully</h3>
          <p>
            You can update your details at any time from{' '}
            <Link href={buildMyDetailsHref()}>manage my details</Link>.
          </p>
        </Alert>
      )}
      {requestedNewEmail && (
        <Alert type="success" showOnce="requestedNewEmail">
          <h3>Email update requested</h3>
          <p>
            We&rsquo;ve sent a verification email to your new address. Check your inbox and use the
            link in the email to verify it. Once it&rsquo;s verified, log in with it to complete the
            change.
          </p>
        </Alert>
      )}
      {mfaUpdated && (
        <Alert type="success" showOnce="mfaUpdated">
          <h3>Two-step verification updated</h3>
          <p>{mfaUpdatedMessages[mfaUpdated]}</p>
          <p>
            You can change your security settings at any time from{' '}
            <Link href={buildMyDetailsHref()}>manage my details</Link>.
          </p>
        </Alert>
      )}
      <PageHeader backLink={<BackLink href="/portal">Back</BackLink>} heading="Manage details" />
      {!me || error ? (
        <ErrorState>{errorMessages.failedToRetrieveCurrentUser}</ErrorState>
      ) : (
        <>
          <UserAuthenticationDetails
            currentUser={me}
            actions={{
              changePassword: confirmIdentityHref,
              changeMfa: {
                primary: authAppLink,
                secondary: smsLink,
              },
              addBackupMfa: buildAddBackupMfaLink(me.mfaInformation),
            }}
          />
          <UserDetails user={me} />
        </>
      )}
    </>
  )
}
