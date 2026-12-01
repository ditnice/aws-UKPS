import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'

import { HeadOfficeContactDetailsForm } from './_components/HeadOfficeContactDetailsForm'

export default function HeadOfficeContactDetails() {
  return (
    <>
      <PageHeader
        backLink={<BackLink href="/register-organisation/head-office-address">Back</BackLink>}
        heading="Enter the contact details of your head office"
      />
      <p>We&#39;ll use these to contact your organisation if we need to.</p>

      <HeadOfficeContactDetailsForm />
    </>
  )
}
