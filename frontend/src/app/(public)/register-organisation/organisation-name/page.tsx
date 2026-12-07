import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'

import {
  registrationPaths,
  registrationStepLinks,
  type RegistrationPageSearchParams,
} from '../_lib/registrationLinks'

import { organisationNameQuestion, OrganisationNameForm } from './_components/OrganisationNameForm'

export default async function OrganisationName({
  searchParams,
}: {
  searchParams: RegistrationPageSearchParams
}) {
  const { backHref, continueHref } = await registrationStepLinks(searchParams, {
    previous: registrationPaths.organisationType,
    next: registrationPaths.headOfficeAddress,
  })

  return (
    <>
      <PageHeader
        backLink={<BackLink href={backHref}>Back</BackLink>}
        heading={organisationNameQuestion}
      />
      <p>Enter the full registered name of your organisation.</p>

      <OrganisationNameForm continueHref={continueHref} />
    </>
  )
}
