'use client'

import { PaginatedResultsAndFilterSummary } from '@/app/portal/organisations/[id]/_components/PaginatedResultsAndFilterSummary'
import { PaginatedResponseDtoOfAllRecordsItemDto } from '@/client/generated'

import {
  buildQueryFromFilters,
  convertQueryToSearchParams,
  getActiveFilters,
  AllRecordsQuery,
} from '../_lib/allRecordsQuery'

type AllRecordsResultsSummaryProps = {
  query: AllRecordsQuery
  data: PaginatedResponseDtoOfAllRecordsItemDto
}

export const AllRecordsResultsSummary = ({ query, data }: AllRecordsResultsSummaryProps) => (
  <PaginatedResultsAndFilterSummary
    query={query}
    result={data}
    getActiveFilters={getActiveFilters}
    convertFiltersToQuery={buildQueryFromFilters}
    convertQueryToSearchParams={convertQueryToSearchParams}
  />
)
