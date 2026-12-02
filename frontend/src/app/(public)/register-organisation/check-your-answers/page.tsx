import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'

import { registrationPaths } from '../_lib/registrationLinks'

import { RegistrationAnswersSummary } from './_components/RegistrationAnswersSummary'

export default function CheckYourAnswers() {
  return (
    <>
      <PageHeader
        backLink={<BackLink href={registrationPaths.yourEmailAddress}>Back</BackLink>}
        heading="Check your answers before sending your application"
      />

      <RegistrationAnswersSummary />
    </>
  )
}
