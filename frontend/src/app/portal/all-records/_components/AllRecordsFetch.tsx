import { getAllRecords, PaginatedResponseDtoOfAllRecordsItemDto } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { ErrorState } from '@/components/Placeholder/ErrorState'

import { AllRecordsQuery } from '../_lib/allRecordsQuery'

export type AllRecordsFetchProps = {
  query: AllRecordsQuery
  children: (data: PaginatedResponseDtoOfAllRecordsItemDto) => React.ReactElement
}

export const AllRecordsFetch = async ({ query, children }: AllRecordsFetchProps) => {
  const { data: allRecords, error } = await getAllRecords({
    client: await createServerApiClient(),
    query: {
      Search: query.search,
      DisplayStatus: query.displayStatus,
      LastUpdated: query.lastUpdated,
      Watchlist: query.watchlist,
      Page: query.page,
      PageSize: query.pageSize,
      SortBy: query.sortBy,
      SortDirection: query.sortDirection,
    },
  })

  if (!allRecords || error) {
    return (
      <ErrorState>
        There was a problem retrieving the View all records page. Please try again later.
      </ErrorState>
    )
  }

  return children(allRecords)
}
