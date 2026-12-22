import { buildSignInHref, type SignInOptions } from '@/lib/auth/routing'

export const getSignInPageHref = ({
  returnTo,
  ...signInOptions
}: SignInOptions & { returnTo?: string } = {}) => buildSignInHref(returnTo, signInOptions)
