import { describe, expect, it } from 'vitest'

import {
  buildQueryFromFilters,
  convertQueryToSearchParams,
  getActiveFilters,
  parseQueryFromSearchParams,
} from './registrationsQuery'

import type { RegistrationsQuery } from './registrationsQuery'

const query: RegistrationsQuery = {
  search: 'acme & co',
  status: ['RequestedAccess', 'AwaitingSetup'],
  organisationType: ['HorizonScanning'],
  page: 3,
  pageSize: 25,
  sortBy: 'ChampionEmail',
  sortDirection: 'Ascending',
}

describe('registrations query parsing', () => {
  it('sorts by when the request was made, newest first, when search params are absent', () => {
    expect(parseQueryFromSearchParams({})).toEqual({
      search: undefined,
      status: [],
      organisationType: [],
      page: 1,
      pageSize: 10,
      sortBy: 'SubmittedAt',
      sortDirection: 'Descending',
    })
  })

  it('round-trips a query through its search params', () => {
    const params = Object.fromEntries(
      [...new Set(convertQueryToSearchParams(query).keys())].map((key) => {
        const values = convertQueryToSearchParams(query).getAll(key)
        return [key, values.length > 1 ? values : values[0]]
      }),
    )

    expect(parseQueryFromSearchParams(params)).toEqual(query)
  })

  it('discards unknown values and statuses organisations never have', () => {
    expect(
      parseQueryFromSearchParams({
        status: ['Inactive', 'Deactivated', 'Removed', 'unknown'],
        organisationType: ['horizonScanning', 'StrategicReporting'],
        sortBy: 'unknown',
        sortDirection: 'ascending',
      }),
    ).toMatchObject({
      status: ['Removed'],
      organisationType: ['StrategicReporting'],
      sortBy: 'SubmittedAt',
      sortDirection: 'Descending',
    })
  })
})

describe('registrations active filters', () => {
  it('labels the search, statuses and organisation types', () => {
    expect(getActiveFilters(query).map((filter) => filter.label)).toEqual([
      'acme & co',
      'Requested',
      'Signed, awaiting setup',
      'Horizon scanning',
    ])
  })

  it('rebuilds the query without a removed filter', () => {
    const remaining = getActiveFilters(query).filter((filter) => filter.value !== 'RequestedAccess')

    expect(buildQueryFromFilters(remaining, query)).toEqual({
      ...query,
      status: ['AwaitingSetup'],
    })
  })
})
