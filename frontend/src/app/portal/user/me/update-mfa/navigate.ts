export type TotpMfaPageParams = { verify?: boolean }

export const withTotpMfaPageParams = (path: string, { verify }: TotpMfaPageParams) =>
  verify ? `${path}?verify=true` : path

export const buildUpdateUserMfaLink = (params: TotpMfaPageParams = {}) =>
  withTotpMfaPageParams('/portal/user/me/update-mfa', params)
