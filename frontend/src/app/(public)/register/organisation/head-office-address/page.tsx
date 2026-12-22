import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'

import {
  registrationPaths,
  registrationStepLinks,
  type RegistrationPageSearchParams,
} from '../_lib/registrationLinks'

import { HeadOfficeAddressForm } from './_components/HeadOfficeAddressForm'

export default async function HeadOfficeAddress({
  searchParams,
}: {
  searchParams: RegistrationPageSearchParams
}) {
  const { backHref, continueHref } = await registrationStepLinks(searchParams, {
    previous: registrationPaths.organisationName,
    next: registrationPaths.headOfficeContactDetails,
  })

  return (
    <>
      <PageHeader
        backLink={<BackLink href={backHref}>Back</BackLink>}
        heading="Enter the address of your head office"
      />
      <p>We&#39;ll use this to confirm your organisation details.</p>

      <HeadOfficeAddressForm continueHref={continueHref} />
    </>
  )
}
