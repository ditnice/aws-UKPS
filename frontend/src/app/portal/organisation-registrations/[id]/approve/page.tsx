import { notFound } from 'next/navigation'

import { OrganisationRegistrationAction } from '@/client/generated'
import { getOrganisationRegistration } from '@/client/generated/sdk.gen'
import { createServerApiClient } from '@/client/server-api'
import { BackLinkBrowser } from '@/components/BackLinkBrowser/BackLinkBrowser'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import { ErrorState } from '@/components/Placeholder/ErrorState'

import ApproveOrganisationControls from './ApproveOrganisationControl'

type ApproveOrganisationPageProps = {
  params: Promise<{ id: string }>
}
export default async function ApproveOrganisationPage({ params }: ApproveOrganisationPageProps) {
  const { id } = await params
  const registrationId = Number(id)
  if (!Number.isInteger(registrationId)) {
    notFound()
  }
  return (
    <>
      <PageHeader heading="Approve organisation request" backLink={<BackLinkBrowser />} />
      {await PageContent({ registrationId })}
    </>
  )
}
const PageContent = async ({ registrationId }: { registrationId: number }) => {
  const apiClient = await createServerApiClient()
  const {
    data: registration,
    error,
    response,
  } = await getOrganisationRegistration({
    path: { id: registrationId },
    client: apiClient,
  })
  if (response?.status === 404) {
    notFound()
  }
  if (!registration || error) {
    return (
      <ErrorState>An error occurred when trying to retrieve the registration request.</ErrorState>
    )
  }
  if (!registration.permittedActions.includes(OrganisationRegistrationAction.APPROVE)) {
    return <ErrorState>You cannot approve this registration request.</ErrorState>
  }
  return (
    <>
      <p>You are about to approve “{registration.organisationName}”.</p>
      <p>This will send the user agreement to the nominated signing authority.</p>
      <ApproveOrganisationControls registrationId={registrationId} />
    </>
  )
}
