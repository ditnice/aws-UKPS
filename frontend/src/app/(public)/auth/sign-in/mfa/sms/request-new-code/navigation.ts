export type BuildSignInSmsMfaRequestNewCodeHrefArgs = {
  returnTo?: string
}
export const buildSignInSmsMfaRequestNewCodeHref = ({
  returnTo,
}: BuildSignInSmsMfaRequestNewCodeHrefArgs) => {
  const params = new URLSearchParams()

  if (returnTo) {
    params.set('returnTo', returnTo)
  }

  const query = params.toString()

  return query
    ? `/auth/sign-in/mfa/sms/request-new-code?${query}`
    : `/auth/sign-in/mfa/sms/request-new-code`
}
