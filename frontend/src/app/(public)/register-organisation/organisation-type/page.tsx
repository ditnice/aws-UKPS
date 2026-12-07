import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'

import {
  registrationPaths,
  registrationStepLinks,
  type RegistrationPageSearchParams,
} from '../_lib/registrationLinks'

import { organisationTypeQuestion, OrganisationTypeForm } from './_components/OrganisationTypeForm'

export default async function OrganisationType({
  searchParams,
}: {
  searchParams: RegistrationPageSearchParams
}) {
  const { backHref, continueHref } = await registrationStepLinks(searchParams, {
    previous: registrationPaths.overview,
    next: registrationPaths.organisationName,
  })

  return (
    <>
      <PageHeader
        backLink={<BackLink href={backHref}>Back</BackLink>}
        heading={organisationTypeQuestion}
      />

      <OrganisationTypeForm continueHref={continueHref} />
    </>
  )
}
