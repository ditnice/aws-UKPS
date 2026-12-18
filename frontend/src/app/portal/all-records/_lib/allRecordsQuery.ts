import {
  GetAllRecordsSortValue,
  LastUpdatedPeriod,
  SortDirection,
  WatchlistFilter,
} from '@/client/generated'
import { parsePage, parsePageSize } from '@/lib/search-and-filter/pagination'
import { parseMulti, parseSortDirection } from '@/lib/search-and-filter/query'

import {
  displayStatusLabels,
  lastUpdatedLabels,
  visibleStatuses,
  watchlistLabels,
  watchlistOptions,
  type VisibleStatus,
} from './labels'

type Filter = (
  | { key: 'search'; value: string }
  | { key: 'status'; value: VisibleStatus }
  | { key: 'last-updated'; value: LastUpdatedPeriod }
  | { key: 'watchlist'; value: WatchlistFilter }
) & { label: string }

export type AllRecordsSearchParams = {
  action?: string
  search?: string
  displayStatus?: string | string[]
  lastUpdated?: string
  page?: string
  pageSize?: string
  sortBy?: string
  sortDirection?: string
  watchlist?: string | string[]
}

export type AllRecordsQuery = {
  search?: string
  displayStatus?: VisibleStatus[]
  lastUpdated?: LastUpdatedPeriod
  page?: number
  pageSize?: number
  sortBy?: GetAllRecordsSortValue
  sortDirection?: SortDirection
  watchlist?: WatchlistFilter[]
}

export const getActiveFilters = (query: AllRecordsQuery): Filter[] => [
  ...(query.search ? [{ key: 'search', value: query.search, label: query.search } as const] : []),
  ...(query.displayStatus?.map(
    (status) => ({ key: 'status', value: status, label: displayStatusLabels[status] }) as const,
  ) ?? []),
  ...(query.watchlist?.map(
    (option) => ({ key: 'watchlist', value: option, label: watchlistLabels[option] }) as const,
  ) ?? []),
  ...(query.lastUpdated
    ? [
        {
          key: 'last-updated',
          value: query.lastUpdated,
          label: lastUpdatedLabels[query.lastUpdated],
        } as const,
      ]
    : []),
]

export const buildQueryFromFilters = (
  filters: Filter[],
  initialQuery: AllRecordsQuery,
): AllRecordsQuery => ({
  ...initialQuery,
  search: filters.find((f) => f.key === 'search')?.value,
  displayStatus: filters.filter((f) => f.key === 'status').map((f) => f.value),
  lastUpdated: filters.find((f) => f.key === 'last-updated')?.value,
  watchlist: filters.filter((f) => f.key === 'watchlist').map((f) => f.value),
})

const parseLastUpdated = (value: string | undefined): LastUpdatedPeriod | undefined =>
  Object.values(LastUpdatedPeriod).find((period) => period === value)

export const parseQueryFromSearchParams = (
  searchParams: AllRecordsSearchParams,
): AllRecordsQuery => ({
  search: searchParams.search,
  displayStatus: parseMulti(searchParams.displayStatus, visibleStatuses),
  lastUpdated: parseLastUpdated(searchParams.lastUpdated),
  page: parsePage(searchParams.page),
  pageSize: parsePageSize(searchParams.pageSize),
  sortBy: Object.values(GetAllRecordsSortValue).includes(
    searchParams.sortBy as GetAllRecordsSortValue,
  )
    ? (searchParams.sortBy as GetAllRecordsSortValue)
    : 'LastUpdated',
  sortDirection: parseSortDirection(searchParams.sortDirection) ?? 'Descending',
  watchlist: parseMulti(searchParams.watchlist, watchlistOptions),
})

export const convertQueryToSearchParams = (query: AllRecordsQuery): URLSearchParams => {
  const searchParams = new URLSearchParams()

  for (const [key, value] of Object.entries(query)) {
    if (value == null) continue

    if (Array.isArray(value)) {
      value.forEach((v) => searchParams.append(key, String(v)))
    } else {
      searchParams.set(key, String(value))
    }
  }

  return searchParams
}
