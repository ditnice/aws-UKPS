import { notFound } from 'next/navigation'

import { getUserDetailsWithinOrganisation } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import { ErrorState } from '@/components/Placeholder/ErrorState'
import { requireStepUp } from '@/lib/auth/step-up/stepUpToken'

import { buildViewUserDetailsHref } from '../details/navigation'

import { buildConfirmResetUsersMfaHref, parseTypedProps } from './navigations'
import ResetUserMfaControls from './ResetUserMfaControls'

type ConfirmResetUsersMfaPageProps = {
  params: Promise<{ id: string; userId: string }>
}

const ConfirmResetUsersMfaPage = async ({ params }: ConfirmResetUsersMfaPageProps) => {
  const typesParams = parseTypedProps(await params)
  const { organisationId, userId } = typesParams
  await requireStepUp({ returnTo: buildConfirmResetUsersMfaHref({ organisationId, userId }) })

  return (
    <>
      <PageHeader
        heading="Reset authenticator"
        backLink={
          <BackLink href={buildViewUserDetailsHref({ organisationId, userId })}>Back</BackLink>
        }
      />
      <PageContent organisationId={organisationId} userId={userId} />
    </>
  )
}

const PageContent = async ({
  organisationId,
  userId,
}: {
  organisationId: number
  userId: number
}) => {
  const apiClient = await createServerApiClient()
  const {
    data: user,
    error,
    response,
  } = await getUserDetailsWithinOrganisation({
    path: { organisationId, userId },
    client: apiClient,
  })

  if (response?.status === 404) notFound()

  if (!user || error) {
    return <ErrorState>An error occurred when trying to retrieve the user.</ErrorState>
  }

  return (
    <>
      <p>
        You are about to reset multi-factor authentication for <strong>{user.workEmail}</strong>.
      </p>
      <p>They will need to set up a new authenticator when they next sign in.</p>
      <ResetUserMfaControls organisationId={organisationId} userId={userId} />
    </>
  )
}

export default ConfirmResetUsersMfaPage
