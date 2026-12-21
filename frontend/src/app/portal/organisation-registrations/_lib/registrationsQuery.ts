import {
  GetOrganisationRegistrationsSortValue,
  OrganisationRegistrationType,
  SortDirection,
} from '@/client/generated'
import { parsePage, parsePageSize } from '@/lib/search-and-filter/pagination'
import { parseMulti, parseSortDirection } from '@/lib/search-and-filter/query'

import {
  organisationTypeLabels,
  registrationStatusLabels,
  registrationStatuses,
  type RegistrationStatus,
} from './labels'

type Filter = (
  | { key: 'search'; value: string }
  | { key: 'status'; value: RegistrationStatus }
  | { key: 'organisation-type'; value: OrganisationRegistrationType }
) & {
  label: string
}

export type RegistrationsSearchParams = {
  search?: string
  status?: string | string[]
  organisationType?: string | string[]
  page?: string
  pageSize?: string
  sortBy?: string
  sortDirection?: string
  action?: string | string[]
}

export type RegistrationsQuery = {
  search?: string
  status?: Array<RegistrationStatus>
  organisationType?: Array<OrganisationRegistrationType>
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
  ...(query.organisationType?.map(
    (type) =>
      ({ key: 'organisation-type', value: type, label: organisationTypeLabels[type] }) as const,
  ) ?? []),
]

export const buildQueryFromFilters = (
  filters: Filter[],
  initialQuery: RegistrationsQuery,
): RegistrationsQuery => ({
  ...initialQuery,
  search: filters.find((f) => f.key === 'search')?.value,
  status: filters.filter((f) => f.key === 'status').map((f) => f.value),
  organisationType: filters.filter((f) => f.key === 'organisation-type').map((f) => f.value),
})

export const parseQueryFromSearchParams = (
  searchParams: RegistrationsSearchParams,
): RegistrationsQuery => ({
  search: searchParams.search,
  status: parseMulti(searchParams.status, registrationStatuses),
  organisationType: parseMulti(
    searchParams.organisationType,
    Object.values(OrganisationRegistrationType),
  ),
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
