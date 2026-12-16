'use client'

import { PaginatedResultsAndFilterSummary } from '@/app/portal/organisations/[id]/_components/PaginatedResultsAndFilterSummary'
import { PaginatedResponseDtoOfOrganisationRegistrationListItemDto } from '@/client/generated'

import {
  buildQueryFromFilters,
  convertQueryToSearchParams,
  getActiveFilters,
  RegistrationsQuery,
} from '../_lib/registrationsQuery'

type RegistrationsResultsSummaryProps = {
  query: RegistrationsQuery
  data: PaginatedResponseDtoOfOrganisationRegistrationListItemDto
}

export const RegistrationsResultsSummary = ({ query, data }: RegistrationsResultsSummaryProps) => (
  <PaginatedResultsAndFilterSummary
    query={query}
    result={data}
    getActiveFilters={getActiveFilters}
    convertFiltersToQuery={buildQueryFromFilters}
    convertQueryToSearchParams={convertQueryToSearchParams}
  />
)
