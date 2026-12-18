import { unstable_rethrow } from 'next/navigation'
import 'server-only'

import {
  type ApprovalBody,
  AuthenticationFailCode,
  getUsersMe,
  type UserRole,
  type OrganisationType,
} from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'

export type UserOrganisationContext = {
  organisationId: number
  organisationName: string
  hasMultipleOrganisations: boolean
  userRole: UserRole
  organisationType: OrganisationType
  /** Set when the selected organisation is an approval body. */
  approvalBody?: ApprovalBody
}

const organisationSelectionFailCodes: ReadonlySet<AuthenticationFailCode | null | undefined> =
  new Set([
    AuthenticationFailCode.SELECTED_ORGANISATION_REQUIRED,
    AuthenticationFailCode.SELECTED_ORGANISATION_IS_NOT_VALID,
    AuthenticationFailCode.SELECTED_ORGANISATION_MISMATCH,
  ])

// Returns undefined when the user has not selected an organisation. The plain fetch replaces the
// server client's redirecting fetch, which would otherwise loop on the organisation select page.
export async function getUserOrganisationContext(): Promise<UserOrganisationContext | undefined> {
  try {
    const { data, error } = await getUsersMe({
      client: await createServerApiClient(),
      fetch: globalThis.fetch,
    })

    if (error && !organisationSelectionFailCodes.has(error.code)) {
      console.error('Fetching user organisation context failed', { error })
    }

    return data
      ? {
          organisationId: data.organisationId,
          organisationName: data.organisationName,
          hasMultipleOrganisations: data.hasMultipleOrganisations,
          userRole: data.userRole,
          organisationType: data.organisationType,
          approvalBody: data.approvalBody ?? undefined,
        }
      : undefined
  } catch (error) {
    unstable_rethrow(error)
    return undefined
  }
}
