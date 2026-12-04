import { notFound } from 'next/navigation'

import { parsePositiveInteger } from '@/lib/valueParsing'

export type SearchParams = { updated?: string; requestedNewEmail?: string }

// The names of the search parameters, for code that refers to them by name (e.g. Alert's showOnce).
// The mapped type makes each value match its key, so renaming a SearchParams key fails to compile here.
export const searchParamNames = {
  updated: 'updated',
  requestedNewEmail: 'requestedNewEmail',
} as const satisfies { [K in keyof SearchParams]-?: K }
export type PageParams = {
  // Next.js route params arrive as strings at runtime, whatever the type says
  params: Promise<{ id: string; userId: string }>
  searchParams: Promise<SearchParams>
}

export type TypedParams = {
  userId: number
  organisationId: number
  updated?: true
  requestedNewEmail?: true
}

const convertStringToFlag = (input: string | undefined): true | undefined => {
  return typeof input === 'string' && input?.toLocaleLowerCase() === `${true}` ? true : undefined
}

export const parseTypedParams = async (pageParams: PageParams): Promise<TypedParams> => {
  const { id, userId } = await pageParams.params
  const { updated, requestedNewEmail } = await pageParams.searchParams

  return {
    organisationId: parsePositiveInteger(id) ?? notFound(),
    userId: parsePositiveInteger(userId) ?? notFound(),
    updated: convertStringToFlag(updated),
    requestedNewEmail: convertStringToFlag(requestedNewEmail),
  }
}

export const buildViewUserDetailsHref = ({ userId, organisationId }: TypedParams) => {
  return `/portal/organisations/${organisationId}/users/${userId}/details`
}
