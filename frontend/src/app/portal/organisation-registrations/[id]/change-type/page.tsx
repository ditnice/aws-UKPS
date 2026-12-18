import { notFound } from 'next/navigation'

import { organisationRegistrationTypeLabels } from '@/app/portal/_lib/organisationRegistrationTypes'
import { getOrganisationRegistration } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { BackLinkBrowser } from '@/components/BackLinkBrowser/BackLinkBrowser'
import { PageHeader } from '@/components/PageHeader/PageHeader'

import ChangeOrganisationTypeActions from './_components/ChangeOrganisationTypeActions'

interface Props {
  params: Promise<{ id: string }>
}

export default async function ChangeOrganisationType({ params }: Props) {
  const { id } = await params
  const registrationId = Number(id)

  if (!Number.isInteger(registrationId)) {
    notFound()
  }
  const apiClient = await createServerApiClient()
  const { data: registration, response } = await getOrganisationRegistration({
    client: apiClient,
    path: { id: registrationId },
  })

  if (response?.status === 404) {
    notFound()
  }

  if (!registration) {
    return (
      <>
        <PageHeader backLink={<BackLinkBrowser />} heading="Change organisation type request" />
        <p role="alert">
          There was a problem retrieving the registration request. Please try again later.
        </p>
      </>
    )
  }
  return (
    <>
      <PageHeader backLink={<BackLinkBrowser />} heading="Change organisation type request" />
      <p>
        {registration.organisationName} have registered as a {}
        {organisationRegistrationTypeLabels[registration.scope]} organisation. By changing the
        organisation type this will resubmit the registration to the relevant approval body.
      </p>
      <ChangeOrganisationTypeActions
        registrationId={registrationId}
        scopeChangeOptions={registration.scopeChangeOptions}
      />
    </>
  )
}
