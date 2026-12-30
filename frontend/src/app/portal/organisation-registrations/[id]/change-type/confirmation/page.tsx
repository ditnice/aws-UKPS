import { notFound } from 'next/navigation'

import { OrganisationRegistrationAction } from '@/client/generated'
import { getOrganisationRegistration } from '@/client/generated/sdk.gen'
import { createServerApiClient } from '@/client/server-api'
import { BackLinkBrowser } from '@/components/BackLinkBrowser/BackLinkBrowser'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import { ErrorState } from '@/components/Placeholder/ErrorState'

import ChangeOrganisationTypeControl from './ChangeOrganisationControl'

type ChangeOrganisationTypePageProps = {
  params: Promise<{ id: string }>
}

export default async function ChangeOrganisationTypePage({
  params,
}: ChangeOrganisationTypePageProps) {
  const { id } = await params
  const registrationId = Number(id)

  if (!Number.isInteger(registrationId)) {
    notFound()
  }

  return (
    <>
      <PageHeader heading="Confirm change of organisation type" backLink={<BackLinkBrowser />} />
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

  if (!registration.permittedActions.includes(OrganisationRegistrationAction.CHANGE_SCOPE)) {
    return <ErrorState>You cannot change the organisation type of this request.</ErrorState>
  }

  return (
    <ChangeOrganisationTypeControl
      registrationId={registrationId}
      organisationName={registration.organisationName}
      scopeChangeOptions={registration.scopeChangeOptions}
    />
  )
}
