import { checkAnswersReturnTo } from '@/lib/dynamic-form/links'

/** The pages of the organisation registration journey, in order. */
export const registrationPaths = {
  overview: '/register/organisation',
  organisationType: '/register/organisation/organisation-type',
  organisationName: '/register/organisation/organisation-name',
  headOfficeAddress: '/register/organisation/head-office-address',
  headOfficeContactDetails: '/register/organisation/head-office-contact-details',
  signingAuthority: '/register/organisation/signing-authority',
  yourDetails: '/register/organisation/your-details',
  checkYourAnswers: '/register/organisation/check-your-answers',
  registrationSubmitted: '/register/organisation/registration-submitted',
} as const

/** The value of the `action` parameter that shows the submitted banner, once, on arrival. */
export const registrationSubmittedAction = 'submitted'

/** Where the user goes once their registration is sent, with the submitted banner showing. */
export const registrationSubmittedHref = `${registrationPaths.registrationSubmitted}?${new URLSearchParams({ action: registrationSubmittedAction })}`

/**
 * A link from check your answers to a question page, so continuing returns the user there. Give
 * the field's id when the page asks more than one question, so each link leads to its own field.
 */
export const changeAnswerHref = (path: string, fieldId?: string) =>
  `${path}?${new URLSearchParams({ returnTo: checkAnswersReturnTo })}${fieldId ? `#${fieldId}` : ''}`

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
