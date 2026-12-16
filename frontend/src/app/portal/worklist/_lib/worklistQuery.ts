import { GetQaWorklistSortValue, QaRecordType, SortDirection } from '@/client/generated'
import { parsePage, parsePageSize } from '@/lib/search-and-filter/pagination'
import { parseMulti, parseSortDirection } from '@/lib/search-and-filter/query'

import { qaRecordTypeLabels } from './labels'

type Filter = ({ key: 'search'; value: string } | { key: 'record-type'; value: QaRecordType }) & {
  label: string
}

export type WorklistSearchParams = {
  action?: string
  search?: string
  qaRecordType?: string | string[]
  page?: string
  pageSize?: string
  sortBy?: string
  sortDirection?: string
}

export type WorklistQuery = {
  search?: string
  qaRecordType?: Array<QaRecordType>
  page?: number
  pageSize?: number
  sortBy?: GetQaWorklistSortValue
  sortDirection?: SortDirection
}

export const getActiveFilters = (query: WorklistQuery): Filter[] => [
  ...(query.search ? [{ key: 'search', value: query.search, label: query.search } as const] : []),
  ...(query.qaRecordType?.map(
    (type) => ({ key: 'record-type', value: type, label: qaRecordTypeLabels[type] }) as const,
  ) ?? []),
]

export const buildQueryFromFilters = (
  filters: Filter[],
  initialQuery: WorklistQuery,
): WorklistQuery => ({
  ...initialQuery,
  search: filters.find((f) => f.key === 'search')?.value,
  qaRecordType: filters.filter((f) => f.key === 'record-type').map((f) => f.value),
})

export const parseQueryFromSearchParams = (searchParams: WorklistSearchParams): WorklistQuery => ({
  search: searchParams.search,
  qaRecordType: parseMulti(searchParams.qaRecordType, Object.values(QaRecordType)),
  page: parsePage(searchParams.page),
  pageSize: parsePageSize(searchParams.pageSize),
  sortBy: Object.values(GetQaWorklistSortValue).includes(
    searchParams.sortBy as GetQaWorklistSortValue,
  )
    ? (searchParams.sortBy as GetQaWorklistSortValue)
    : 'QaRecordType',
  sortDirection: parseSortDirection(searchParams.sortDirection) ?? 'Ascending',
})

export const convertQueryToSearchParams = (query: WorklistQuery): URLSearchParams => {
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
