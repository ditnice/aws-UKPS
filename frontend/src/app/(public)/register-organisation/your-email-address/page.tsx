import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'

import {
  registrationPaths,
  registrationStepLinks,
  type RegistrationPageSearchParams,
} from '../_lib/registrationLinks'

import { YourEmailAddressForm } from './_components/YourEmailAddressForm'

export default async function YourEmailAddress({
  searchParams,
}: {
  searchParams: RegistrationPageSearchParams
}) {
  const { backHref, continueHref } = await registrationStepLinks(searchParams, {
    previous: registrationPaths.signingAuthority,
    next: registrationPaths.checkYourAnswers,
  })

  return (
    <>
      <PageHeader
        backLink={<BackLink href={backHref}>Back</BackLink>}
        heading="Enter your email address"
      />

      <YourEmailAddressForm continueHref={continueHref} />
    </>
  )
}
