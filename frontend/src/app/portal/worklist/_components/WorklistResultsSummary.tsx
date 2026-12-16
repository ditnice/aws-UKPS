'use client'

import { PaginatedResultsAndFilterSummary } from '@/app/portal/organisations/[id]/_components/PaginatedResultsAndFilterSummary'
import { PaginatedResponseDtoOfQaWorklistItemDto } from '@/client/generated'

import {
  buildQueryFromFilters,
  convertQueryToSearchParams,
  getActiveFilters,
  WorklistQuery,
} from '../_lib/worklistQuery'

type WorklistResultsSummaryProps = {
  query: WorklistQuery
  data: PaginatedResponseDtoOfQaWorklistItemDto
}

export const WorklistResultsSummary = ({ query, data }: WorklistResultsSummaryProps) => (
  <PaginatedResultsAndFilterSummary
    query={query}
    result={data}
    getActiveFilters={getActiveFilters}
    convertFiltersToQuery={buildQueryFromFilters}
    convertQueryToSearchParams={convertQueryToSearchParams}
  />
)
