import { Alert } from '@/components/Alert/Alert'
import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'

import { SigningAuthorityForm } from './_components/SigningAuthorityForm'

export default function SigningAuthority() {
  return (
    <>
      <Alert type="info">
        <h3>Who can you nominate as the signing authority?</h3>
        <p>
          A signing authority is a person legally able to agree to contracts or official documents
          on behalf of your organisation.
        </p>
      </Alert>

      <PageHeader
        backLink={
          <BackLink href="/register-organisation/head-office-contact-details">Back</BackLink>
        }
        heading="Signing authority details"
      />
      <p>
        We will send a copy of your organisation agreement to this person&#39;s email so they can
        digitally sign it.
      </p>

      <SigningAuthorityForm />
    </>
  )
}
