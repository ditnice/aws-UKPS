import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'

import { organisationTypeQuestion, OrganisationTypeForm } from './_components/OrganisationTypeForm'

export default function OrganisationType() {
  return (
    <>
      <PageHeader
        backLink={<BackLink href="/register-organisation">Back</BackLink>}
        heading={organisationTypeQuestion}
      />

      <OrganisationTypeForm />
    </>
  )
}
