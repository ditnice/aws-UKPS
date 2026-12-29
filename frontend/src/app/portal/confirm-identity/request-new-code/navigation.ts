import { getPortalReturnTo } from '../navigation'

export const getConfirmIdentityRequestNewCodePageHref = ({ returnTo }: { returnTo: string }) => {
  const params = new URLSearchParams()
  const safeReturnTo = getPortalReturnTo(returnTo)
  if (safeReturnTo) params.set('returnTo', safeReturnTo)

  return `/portal/confirm-identity/request-new-code?${params}`
}
