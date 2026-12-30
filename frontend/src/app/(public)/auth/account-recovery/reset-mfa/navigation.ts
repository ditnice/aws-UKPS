export type SearchParams = { token?: string | string[] }

export type PageParams = { searchParams: Promise<SearchParams> }

export type ResetMfaArgs = { token: string }

// Next.js passes an array when a param repeats in the URL.
export const parseResetMfaArgs = async ({
  searchParams,
}: PageParams): Promise<Partial<ResetMfaArgs>> => {
  const { token } = await searchParams
  const value = Array.isArray(token) ? token[0] : token
  return { token: value?.trim() || undefined }
}

// The backend's MfaResetLinkCreator builds this path for the email.
export const createResetMfaHref = ({ token }: ResetMfaArgs) =>
  `/auth/account-recovery/reset-mfa?${new URLSearchParams({ token })}`
