import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'

import {
  registrationPaths,
  registrationStepLinks,
  type RegistrationPageSearchParams,
} from '../_lib/registrationLinks'

import { YourDetailsForm } from './_components/YourDetailsForm'

export default async function YourDetails({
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
        heading="Enter your details"
      />

      <YourDetailsForm continueHref={continueHref} />
    </>
  )
}
