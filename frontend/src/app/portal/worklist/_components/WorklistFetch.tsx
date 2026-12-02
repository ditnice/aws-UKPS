import { getQaWorklist, PaginatedResponseDtoOfQaWorklistItemDto } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { ErrorState } from '@/components/Placeholder/ErrorState'

import { WorklistQuery } from '../_lib/worklistQuery'

export type WorklistFetchProps = {
  query: WorklistQuery
  children: (data: PaginatedResponseDtoOfQaWorklistItemDto) => React.ReactElement
}

export const WorklistFetch = async ({ query, children }: WorklistFetchProps) => {
  const { data: worklist, error } = await getQaWorklist({
    client: await createServerApiClient(),
    query: {
      Search: query.search,
      QaRecordType: query.qaRecordType,
      Page: query.page,
      PageSize: query.pageSize,
      SortBy: query.sortBy,
      SortDirection: query.sortDirection,
    },
  })

  if (!worklist || error) {
    return (
      <ErrorState>
        There was a problem retrieving the QA worklist. Please try again later.
      </ErrorState>
    )
  }

  return children(worklist)
}
