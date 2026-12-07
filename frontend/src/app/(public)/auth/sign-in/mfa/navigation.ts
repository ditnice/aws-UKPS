import { getSafeReturnTo } from '@/lib/auth/routing'

export type TypedPageParams = {
  returnTo?: string
}

export type PageParams = {
  searchParams: Promise<{ returnTo?: string }>
}

export const parseTypedPageParams = async (pageParams: PageParams): Promise<TypedPageParams> => {
  const { returnTo } = await pageParams.searchParams

  return {
    returnTo: getSafeReturnTo(returnTo) ? returnTo : undefined,
  }
}

export const buildSignInMfaHref = ({ returnTo }: TypedPageParams) => {
  const params = new URLSearchParams()

  if (returnTo) {
    params.set('returnTo', returnTo)
  }

  const query = params.toString()

  return query ? `/auth/sign-in/mfa?${query}` : `/auth/sign-in/mfa`
}
