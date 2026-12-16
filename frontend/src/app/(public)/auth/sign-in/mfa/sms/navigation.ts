export type BuildSignInMfaSmsHrefArgs = {
  returnTo?: string
}

export const buildSignInMfaSmsHref = ({ returnTo }: BuildSignInMfaSmsHrefArgs) => {
  const params = new URLSearchParams()

  if (returnTo) {
    params.set('returnTo', returnTo)
  }

  const query = params.toString()

  return query ? `/auth/sign-in/mfa/sms?${query}` : `/auth/sign-in/mfa/sms`
}
