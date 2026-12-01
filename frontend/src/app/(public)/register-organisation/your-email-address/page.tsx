import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'

import { YourEmailAddressForm } from './_components/YourEmailAddressForm'

export default function YourEmailAddress() {
  return (
    <>
      <PageHeader
        backLink={<BackLink href="/register-organisation/signing-authority">Back</BackLink>}
        heading="Enter your email address"
      />

      <YourEmailAddressForm />
    </>
  )
}
