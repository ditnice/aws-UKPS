import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'

import { HeadOfficeAddressForm } from './_components/HeadOfficeAddressForm'

export default function HeadOfficeAddress() {
  return (
    <>
      <PageHeader
        backLink={<BackLink href="/register-organisation/organisation-name">Back</BackLink>}
        heading="Enter the address of your head office"
      />
      <p>We&#39;ll use this to confirm your organisation details.</p>

      <HeadOfficeAddressForm />
    </>
  )
}
