import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'

import { organisationNameQuestion, OrganisationNameForm } from './_components/OrganisationNameForm'

export default function OrganisationName() {
  return (
    <>
      <PageHeader
        backLink={<BackLink href="/register-organisation/organisation-type">Back</BackLink>}
        heading={organisationNameQuestion}
      />
      <p>Enter the full registered name of your organisation.</p>

      <OrganisationNameForm />
    </>
  )
}
