export type SearchParams = { numberOfPasswordResetRequestsExceeded?: string | string[] }

// The mapped type makes each value match its key, so renaming a SearchParams key fails to compile here.
export const searchParamNames = {
  numberOfPasswordResetRequestsExceeded: 'numberOfPasswordResetRequestsExceeded',
} as const satisfies { [K in keyof SearchParams]-?: K }

export type PageParams = {
  searchParams: Promise<SearchParams>
}

export type AccountRecoveryArgs = {
  numberOfPasswordResetRequestsExceeded?: true
}

// Next.js passes an array when a param repeats in the URL.
const convertStringToFlag = (input: string | string[] | undefined): true | undefined => {
  const value = Array.isArray(input) ? input[0] : input
  return value?.toLocaleLowerCase() === `${true}` ? true : undefined
}

export const parseAccountRecoveryArgs = async ({
  searchParams,
}: PageParams): Promise<AccountRecoveryArgs> => {
  const { numberOfPasswordResetRequestsExceeded } = await searchParams

  return {
    numberOfPasswordResetRequestsExceeded: convertStringToFlag(
      numberOfPasswordResetRequestsExceeded,
    ),
  }
}

export const createAccountRecoveryHref = ({
  numberOfPasswordResetRequestsExceeded,
}: AccountRecoveryArgs = {}) => {
  const query = new URLSearchParams()

  if (numberOfPasswordResetRequestsExceeded) {
    query.set(
      searchParamNames.numberOfPasswordResetRequestsExceeded,
      `${numberOfPasswordResetRequestsExceeded}`,
    )
  }

  const path = '/auth/account-recovery'
  const qs = query.toString()
  return qs ? `${path}?${qs}` : path
}
