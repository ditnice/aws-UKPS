import {
  GetOrganisationRegistrationsSortValue,
  OrganisationRegistrationType,
  SortDirection,
} from '@/client/generated'
import { parsePage, parsePageSize } from '@/lib/search-and-filter/pagination'
import { parseMulti, parseSortDirection } from '@/lib/search-and-filter/query'

import {
  scopeLabels,
  registrationStatusLabels,
  registrationStatuses,
  type RegistrationStatus,
} from './labels'

type Filter = (
  | { key: 'search'; value: string }
  | { key: 'status'; value: RegistrationStatus }
  | { key: 'scope'; value: OrganisationRegistrationType }
) & {
  label: string
}

export type RegistrationsSearchParams = {
  search?: string
  status?: string | string[]
  scope?: string | string[]
  page?: string
  pageSize?: string
  sortBy?: string
  sortDirection?: string
  action?: string | string[]
}

export type RegistrationsQuery = {
  search?: string
  status?: Array<RegistrationStatus>
  scope?: Array<OrganisationRegistrationType>
  page?: number
  pageSize?: number
  sortBy?: GetOrganisationRegistrationsSortValue
  sortDirection?: SortDirection
}

export const getActiveFilters = (query: RegistrationsQuery): Filter[] => [
  ...(query.search ? [{ key: 'search', value: query.search, label: query.search } as const] : []),
  ...(query.status?.map(
    (status) =>
      ({ key: 'status', value: status, label: registrationStatusLabels[status] }) as const,
  ) ?? []),
  ...(query.scope?.map(
    (type) => ({ key: 'scope', value: type, label: scopeLabels[type] }) as const,
  ) ?? []),
]

export const buildQueryFromFilters = (
  filters: Filter[],
  initialQuery: RegistrationsQuery,
): RegistrationsQuery => ({
  ...initialQuery,
  search: filters.find((f) => f.key === 'search')?.value,
  status: filters.filter((f) => f.key === 'status').map((f) => f.value),
  scope: filters.filter((f) => f.key === 'scope').map((f) => f.value),
})

export const parseQueryFromSearchParams = (
  searchParams: RegistrationsSearchParams,
): RegistrationsQuery => ({
  search: searchParams.search,
  status: parseMulti(searchParams.status, registrationStatuses),
  scope: parseMulti(searchParams.scope, Object.values(OrganisationRegistrationType)),
  page: parsePage(searchParams.page),
  pageSize: parsePageSize(searchParams.pageSize),
  sortBy: Object.values(GetOrganisationRegistrationsSortValue).includes(
    searchParams.sortBy as GetOrganisationRegistrationsSortValue,
  )
    ? (searchParams.sortBy as GetOrganisationRegistrationsSortValue)
    : 'SubmittedAt',
  sortDirection: parseSortDirection(searchParams.sortDirection) ?? 'Descending',
})

export const convertQueryToSearchParams = (query: RegistrationsQuery): URLSearchParams => {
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
