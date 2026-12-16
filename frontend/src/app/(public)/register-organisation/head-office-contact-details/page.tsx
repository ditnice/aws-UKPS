import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'

import {
  registrationPaths,
  registrationStepLinks,
  type RegistrationPageSearchParams,
} from '../_lib/registrationLinks'

import { HeadOfficeContactDetailsForm } from './_components/HeadOfficeContactDetailsForm'

export default async function HeadOfficeContactDetails({
  searchParams,
}: {
  searchParams: RegistrationPageSearchParams
}) {
  const { backHref, continueHref } = await registrationStepLinks(searchParams, {
    previous: registrationPaths.headOfficeAddress,
    next: registrationPaths.signingAuthority,
  })

  return (
    <>
      <PageHeader
        backLink={<BackLink href={backHref}>Back</BackLink>}
        heading="Enter the contact details of your head office"
      />
      <p>We&#39;ll use these to contact your organisation if we need to.</p>

      <HeadOfficeContactDetailsForm continueHref={continueHref} />
    </>
  )
}
