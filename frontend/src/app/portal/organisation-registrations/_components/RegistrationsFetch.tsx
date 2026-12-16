import {
  getOrganisationRegistrations,
  PaginatedResponseDtoOfOrganisationRegistrationListItemDto,
} from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { ErrorState } from '@/components/Placeholder/ErrorState'

import { RegistrationsQuery } from '../_lib/registrationsQuery'

export type RegistrationsFetchProps = {
  query: RegistrationsQuery
  children: (data: PaginatedResponseDtoOfOrganisationRegistrationListItemDto) => React.ReactElement
}

export const RegistrationsFetch = async ({ query, children }: RegistrationsFetchProps) => {
  const { data: registrations, error } = await getOrganisationRegistrations({
    client: await createServerApiClient(),
    query: {
      Search: query.search,
      Status: query.status,
      Scope: query.organisationType,
      Page: query.page,
      PageSize: query.pageSize,
      SortBy: query.sortBy,
      SortDirection: query.sortDirection,
    },
  })

  if (!registrations || error) {
    return (
      <ErrorState>
        There was a problem retrieving the registration requests. Please try again later.
      </ErrorState>
    )
  }

  return children(registrations)
}
