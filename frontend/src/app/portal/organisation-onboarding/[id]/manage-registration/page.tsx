import { notFound } from 'next/navigation'

import { getOrganisationRegistration, OrganisationRegistrationAction } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'

import ManageRegistrationActions from './_components/ManageRegistrationActions'

interface Props {
  params: Promise<{ id: string }>
}

export default async function ManageRegistration({ params }: Props) {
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

  // const registration = {
  //     organisationName: 'Test Organisation',
  //     scope: 'TreatmentMedicines',
  //     permittedActions: [
  //         OrganisationRegistrationAction.APPROVE,
  //         OrganisationRegistrationAction.REJECT,
  //         OrganisationRegistrationAction.CHANGE_SCOPE,
  //     ],
  //     scopeChangeOptions: [],
  // }
  const backLink = <BackLink href="/portal/placeholder">Back</BackLink>
  // TODO: make the back button route to different pages for ABPI/JCVI and NICE

  if (!registration) {
    return (
      <>
        <PageHeader backLink={backLink} heading="Manage registration" />
        <p role="alert">
          There was a problem retrieving the registration request. Please try again later.
        </p>
      </>
    )
  }
  return (
    <>
      <PageHeader backLink={backLink} heading="Manage registration" />
      <p>
        {registration.organisationName} have submitted a registration request as a{' '}
        {registration.scope} organisation.
      </p>
      <ManageRegistrationActions
        registrationId={registrationId}
        permittedActions={registration.permittedActions}
      />
    </>
  )
}
