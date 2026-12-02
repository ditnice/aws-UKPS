import { checkAnswersReturnTo } from '@/lib/dynamic-form/links'

/** The pages of the organisation registration journey, in order. */
export const registrationPaths = {
  overview: '/register-organisation',
  organisationType: '/register-organisation/organisation-type',
  organisationName: '/register-organisation/organisation-name',
  headOfficeAddress: '/register-organisation/head-office-address',
  headOfficeContactDetails: '/register-organisation/head-office-contact-details',
  signingAuthority: '/register-organisation/signing-authority',
  yourEmailAddress: '/register-organisation/your-email-address',
  checkYourAnswers: '/register-organisation/check-your-answers',
} as const

/** A link from check your answers to a question page, so continuing returns the user there. */
export const changeAnswerHref = (path: string) =>
  `${path}?${new URLSearchParams({ returnTo: checkAnswersReturnTo })}`

export type RegistrationPageSearchParams = Promise<{ returnTo?: string | string[] }>

/**
 * Where a question page's Back link and Continue button lead: the previous and next pages, or
 * check your answers when the user came from there to change an answer.
 */
export async function registrationStepLinks(
  searchParams: RegistrationPageSearchParams,
  { previous, next }: { previous: string; next: string },
) {
  const { returnTo } = await searchParams
  const returnToCheckAnswers = returnTo === checkAnswersReturnTo
  return {
    backHref: returnToCheckAnswers ? registrationPaths.checkYourAnswers : previous,
    continueHref: returnToCheckAnswers ? registrationPaths.checkYourAnswers : next,
  }
}
