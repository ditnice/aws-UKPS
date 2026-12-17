import { describe, expect, it } from 'vitest'

import {
  buildQueryFromFilters,
  convertQueryToSearchParams,
  getActiveFilters,
  parseQueryFromSearchParams,
} from './allRecordsQuery'

import type { AllRecordsQuery } from './allRecordsQuery'

const query: AllRecordsQuery = {
  search: 'zee & co',
  displayStatus: ['Published', 'OnHold'],
  lastUpdated: 'LastSixMonths',
  watchlist: ['OnWatchlist', 'NotOnWatchlist'],
  page: 3,
  pageSize: 25,
  sortBy: 'Company',
  sortDirection: 'Ascending',
}

describe('all records query parsing', () => {
  it('sorts by last updated, newest first, when search params are absent', () => {
    expect(parseQueryFromSearchParams({})).toEqual({
      search: undefined,
      displayStatus: [],
      lastUpdated: undefined,
      watchlist: [],
      page: 1,
      pageSize: 10,
      sortBy: 'LastUpdated',
      sortDirection: 'Descending',
    })
  })

  it('parses repeated statuses, the last updated period, pagination and sorting without changing the input', () => {
    const params = {
      search: query.search,
      displayStatus: ['Published', 'OnHold'],
      lastUpdated: 'LastSixMonths',
      watchlist: ['OnWatchlist', 'NotOnWatchlist'],
      page: '3',
      pageSize: '25',
      sortBy: 'Company',
      sortDirection: 'Ascending',
    }
    const original = structuredClone(params)

    expect(parseQueryFromSearchParams(params)).toEqual(query)
    expect(params).toEqual(original)
  })

  it('accepts a single status', () => {
    expect(parseQueryFromSearchParams({ displayStatus: 'Archived' }).displayStatus).toEqual([
      'Archived',
    ])
  })

  it('accepts a single watchlist option', () => {
    expect(parseQueryFromSearchParams({ watchlist: 'OnWatchlist' }).watchlist).toEqual([
      'OnWatchlist',
    ])
  })

  it('discards unknown and incorrectly cased watchlist options', () => {
    expect(
      parseQueryFromSearchParams({ watchlist: ['unknown', 'NotOnWatchlist', 'onwatchlist'] })
        .watchlist,
    ).toEqual(['NotOnWatchlist'])
  })

  it.each(['LastMonth', 'LastSixMonths', 'LastYear'])(
    'accepts the %s last updated period',
    (lastUpdated) => {
      expect(parseQueryFromSearchParams({ lastUpdated }).lastUpdated).toBe(lastUpdated)
    },
  )

  it.each(['Draft', 'QAReview'])('discards the %s status, which is never shown', (status) => {
    expect(
      parseQueryFromSearchParams({ displayStatus: [status, 'Published'] }).displayStatus,
    ).toEqual(['Published'])
  })

  it.each(['unknown', 'lastmonth', ''])(
    'discards the unknown or incorrectly cased last updated period "%s"',
    (lastUpdated) => {
      expect(parseQueryFromSearchParams({ lastUpdated }).lastUpdated).toBeUndefined()
    },
  )

  it('discards unknown and incorrectly cased values', () => {
    expect(
      parseQueryFromSearchParams({
        displayStatus: ['unknown', 'Archived', 'onhold'],
        sortBy: 'unknown',
        sortDirection: 'ascending',
        page: '-1',
        pageSize: '20',
      }),
    ).toMatchObject({
      displayStatus: ['Archived'],
      sortBy: 'LastUpdated',
      sortDirection: 'Descending',
      page: 1,
      pageSize: 10,
    })
  })

  it.each([
    'LastUpdated',
    'Id',
    'Company',
    'Indication',
    'GenericNames',
    'UkLicenceDate',
    'Status',
  ])('accepts the %s sort column', (sortBy) => {
    expect(parseQueryFromSearchParams({ sortBy }).sortBy).toBe(sortBy)
  })
})

describe('active all records filters', () => {
  it('returns no active filters for absent or empty values', () => {
    expect(getActiveFilters({})).toEqual([])
    expect(getActiveFilters({ search: '', displayStatus: [], watchlist: [] })).toEqual([])
  })

  it('labels the search, statuses, watchlist options and period in display order', () => {
    expect(getActiveFilters(query)).toEqual([
      { key: 'search', value: 'zee & co', label: 'zee & co' },
      { key: 'status', value: 'Published', label: 'Published' },
      { key: 'status', value: 'OnHold', label: 'On hold' },
      { key: 'watchlist', value: 'OnWatchlist', label: 'On watchlist' },
      { key: 'watchlist', value: 'NotOnWatchlist', label: 'Not on watchlist' },
      { key: 'last-updated', value: 'LastSixMonths', label: 'In the last 6 months' },
    ])
  })

  it('rebuilds the remaining filters while preserving sorting and pagination', () => {
    const original = structuredClone(query)
    const remaining = getActiveFilters(query).filter((filter) => filter.value !== 'OnHold')

    expect(buildQueryFromFilters(remaining, query)).toEqual({
      ...query,
      displayStatus: ['Published'],
    })
    expect(query).toEqual(original)
  })

  it('removes only the last updated filter when its chip is removed', () => {
    const remaining = getActiveFilters(query).filter((filter) => filter.key !== 'last-updated')

    expect(buildQueryFromFilters(remaining, query)).toEqual({
      ...query,
      lastUpdated: undefined,
    })
  })

  it('removes only the matching watchlist option when its chip is removed', () => {
    const remaining = getActiveFilters(query).filter((filter) => filter.value !== 'OnWatchlist')

    expect(buildQueryFromFilters(remaining, query)).toEqual({
      ...query,
      watchlist: ['NotOnWatchlist'],
    })
  })

  it('clears all displayed filters when none remain', () => {
    expect(buildQueryFromFilters([], query)).toEqual({
      ...query,
      search: undefined,
      displayStatus: [],
      lastUpdated: undefined,
      watchlist: [],
    })
  })
})

describe('all records query serialization', () => {
  it('encodes search text and preserves repeated statuses and all query settings', () => {
    const original = structuredClone(query)
    const params = convertQueryToSearchParams(query)

    expect(params.toString()).toContain('search=zee+%26+co')
    expect(params.getAll('displayStatus')).toEqual(['Published', 'OnHold'])
    expect(params.getAll('lastUpdated')).toEqual(['LastSixMonths'])
    expect(params.getAll('watchlist')).toEqual(['OnWatchlist', 'NotOnWatchlist'])
    expect(params.get('page')).toBe('3')
    expect(params.get('pageSize')).toBe('25')
    expect(params.get('sortBy')).toBe('Company')
    expect(params.get('sortDirection')).toBe('Ascending')
    expect(query).toEqual(original)
  })

  it('omits absent values and empty arrays', () => {
    expect(
      convertQueryToSearchParams({
        search: undefined,
        displayStatus: [],
        lastUpdated: undefined,
        watchlist: [],
      }).toString(),
    ).toBe('')
  })

  it('round trips a fully populated query', () => {
    const params = convertQueryToSearchParams(query)

    expect(
      parseQueryFromSearchParams({
        ...Object.fromEntries(params),
        displayStatus: params.getAll('displayStatus'),
        watchlist: params.getAll('watchlist'),
      }),
    ).toEqual(query)
  })
})
