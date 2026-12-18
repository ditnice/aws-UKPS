import { notFound } from 'next/navigation'
import { z } from 'zod'

import { getSafeReturnTo } from '@/lib/auth/routing'

export const reasonParamName = 'reason'

const reasonSchema = z.enum(['expired', 'unknownOutcome', 'codeNotSent'])

export type ConfirmIdentityReason = z.infer<typeof reasonSchema>

export type PageParams = {
  searchParams: Promise<{ returnTo?: string | string[]; reason?: string | string[] }>
}

type TypedPageParams = {
  returnTo: string
  reason?: ConfirmIdentityReason
}

export const getReturnToPath = (returnTo: string): string => returnTo.split(/[?#]/)[0]

export const getPortalReturnTo = (returnTo: unknown): string | undefined => {
  const safeReturnTo = typeof returnTo === 'string' ? getSafeReturnTo(returnTo) : undefined
  if (!safeReturnTo?.startsWith('/portal/')) return undefined

  // The path becomes the step-up cookie's Path, which Next.js does not escape, so these could add
  // cookie attributes or another cookie.
  return /[;,]/.test(getReturnToPath(safeReturnTo)) ? undefined : safeReturnTo
}

export const parseTypedPageParams = async ({
  searchParams,
}: PageParams): Promise<TypedPageParams> => {
  const { returnTo, reason } = await searchParams

  return {
    returnTo: getPortalReturnTo(returnTo) ?? notFound(),
    reason: reasonSchema.safeParse(reason).data,
  }
}

// An unsafe returnTo is left out, so the page responds not found rather than redirecting to it.
export const getConfirmIdentityPageHref = ({ returnTo, reason }: TypedPageParams) => {
  const params = new URLSearchParams()
  const safeReturnTo = getPortalReturnTo(returnTo)
  if (safeReturnTo) params.set('returnTo', safeReturnTo)
  if (reason) params.set(reasonParamName, reason)

  return `/portal/confirm-identity?${params}`
}
