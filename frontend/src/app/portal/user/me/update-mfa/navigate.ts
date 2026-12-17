export type GenerateOtpError = 'unknown-outcome'

export type TotpMfaPageParams = { error?: GenerateOtpError; verify?: boolean }

export const withTotpMfaPageParams = (path: string, { error, verify }: TotpMfaPageParams) => {
  const params = new URLSearchParams()
  if (error) params.set('error', error)
  if (verify) params.set('verify', 'true')

  return params.size ? `${path}?${params}` : path
}

export const buildUpdateUserMfaLink = (params: TotpMfaPageParams = {}) =>
  withTotpMfaPageParams('/portal/user/me/update-mfa', params)
