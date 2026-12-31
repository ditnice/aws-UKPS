import { notFound } from 'next/navigation'

import { getUserDetailsWithinOrganisation } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import { ErrorState } from '@/components/Placeholder/ErrorState'

import { buildOrganisationHref } from '../../../navigation'

import { parseTypedProps, type PageParams } from './navigation'
import ResendInvitationControls from './ResendInvitationControls'

type ResendInvitationPageProps = {
  params: Promise<PageParams>
}

const ResendInvitationPage = async ({ params }: ResendInvitationPageProps) => {
  const { organisationId, userId } = parseTypedProps(await params)

  const {
    data: user,
    error,
    response,
  } = await getUserDetailsWithinOrganisation({
    client: await createServerApiClient(),
    path: { organisationId, userId },
  })

  if (response?.status === 404 || (user && !user.actions.includes('ResendInvitation'))) {
    notFound()
  }

  return (
    <>
      <PageHeader
        heading="Resend invitation"
        backLink={<BackLink href={buildOrganisationHref({ organisationId })}>Back</BackLink>}
      />
      {!user || error ? (
        <ErrorState>An error occurred when trying to retrieve the user.</ErrorState>
      ) : (
        <>
          <p>
            You are about to resend an invitation to <strong>{user.workEmail}</strong>.
          </p>
          <p>
            They will be sent a new link to set up their account. Any link sent previously will stop
            working.
          </p>
          <ResendInvitationControls organisationId={organisationId} userId={userId} />
        </>
      )}
    </>
  )
}

export default ResendInvitationPage
