import { notFound } from 'next/navigation'

import { organisationRegistrationTypeLabels } from '@/app/portal/_lib/organisationRegistrationTypes'
import { OrganisationRegistrationAction } from '@/client/generated'
import { getOrganisationRegistration } from '@/client/generated/sdk.gen'
import { createServerApiClient } from '@/client/server-api'
import { BackLinkBrowser } from '@/components/BackLinkBrowser/BackLinkBrowser'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import { ErrorState } from '@/components/Placeholder/ErrorState'

import ChangeOrganisationTypeControl from './ChangeOrganisationControl'

type ChangeOrganisationTypePageProps = {
  params: Promise<{ id: string }>
  searchParams: Promise<{ scope?: string | string[] }>
}

export default async function ChangeOrganisationTypePage({
  params,
  searchParams,
}: ChangeOrganisationTypePageProps) {
  const { id } = await params
  const { scope } = await searchParams

  const registrationId = Number(id)

  if (!Number.isInteger(registrationId)) {
    notFound()
  }

  return (
    <>
      <PageHeader heading="Confirm change of organisation type" backLink={<BackLinkBrowser />} />
      {await PageContent({ registrationId, scope })}
    </>
  )
}

const PageContent = async ({
  registrationId,
  scope,
}: {
  registrationId: number
  scope?: string | string[]
}) => {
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

  const selectedScope = registration.scopeChangeOptions.find((option) => option === scope)

  if (!selectedScope) {
    return <ErrorState>Unable to determine the new organisation type.</ErrorState>
  }

  return (
    <>
      <p>
        You are about to change the organisation type of {registration.organisationName} to{' '}
        {organisationRegistrationTypeLabels[selectedScope].toLowerCase()}.
      </p>

      <p>This will resubmit the registration request to the relevant approval body.</p>

      <ChangeOrganisationTypeControl
        registrationId={registrationId}
        selectedScope={selectedScope}
      />
    </>
  )
}
