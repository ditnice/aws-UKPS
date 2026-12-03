import { getSafeReturnTo } from '@/lib/auth/routing'

import { buildMyDetailsHref } from '../navigation'

export type SearchParams = { returnTo?: string | string[]; step?: string | string[] }
export type TypedParams = {
  returnTo: string
  step?: 'code'
}

export const confirmIdentityPath = '/portal/user/me/confirm-identity'

export const buildConfirmIdentityHref = ({ returnTo, step }: TypedParams): string => {
  const query = new URLSearchParams()
  if (step) query.set('step', step)
  query.set('returnTo', returnTo)
  return `${confirmIdentityPath}?${query.toString()}`
}

export const parseReturnTo = (returnTo: unknown): string =>
  getSafeReturnTo(typeof returnTo === 'string' ? returnTo : undefined) ?? buildMyDetailsHref()

export const parseTypedParamsFromSearchParams = (searchParams: SearchParams): TypedParams => ({
  returnTo: parseReturnTo(searchParams.returnTo),
  step: searchParams.step === 'code' ? 'code' : undefined,
})
