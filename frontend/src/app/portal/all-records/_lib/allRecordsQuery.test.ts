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
  lastUpdated: ['LastMonth', 'LastYear'],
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
      lastUpdated: [],
      page: 1,
      pageSize: 10,
      sortBy: 'LastUpdated',
      sortDirection: 'Descending',
    })
  })

  it('parses repeated filters, pagination and sorting without changing the input', () => {
    const params = {
      search: query.search,
      displayStatus: ['Published', 'OnHold'],
      lastUpdated: ['LastMonth', 'LastYear'],
      page: '3',
      pageSize: '25',
      sortBy: 'Company',
      sortDirection: 'Ascending',
    }
    const original = structuredClone(params)

    expect(parseQueryFromSearchParams(params)).toEqual(query)
    expect(params).toEqual(original)
  })

  it('accepts a single status and a single period', () => {
    const parsed = parseQueryFromSearchParams({
      displayStatus: 'Archived',
      lastUpdated: 'LastSixMonths',
    })

    expect(parsed.displayStatus).toEqual(['Archived'])
    expect(parsed.lastUpdated).toEqual(['LastSixMonths'])
  })

  it.each(['Draft', 'QAReview'])('discards the %s status, which is never shown', (status) => {
    expect(
      parseQueryFromSearchParams({ displayStatus: [status, 'Published'] }).displayStatus,
    ).toEqual(['Published'])
  })

  it('discards unknown and incorrectly cased values', () => {
    expect(
      parseQueryFromSearchParams({
        displayStatus: ['unknown', 'Archived', 'onhold'],
        lastUpdated: ['unknown', 'LastYear', 'lastmonth'],
        sortBy: 'unknown',
        sortDirection: 'ascending',
        page: '-1',
        pageSize: '20',
      }),
    ).toMatchObject({
      displayStatus: ['Archived'],
      lastUpdated: ['LastYear'],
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
    expect(getActiveFilters({ search: '', displayStatus: [], lastUpdated: [] })).toEqual([])
  })

  it('labels the search, statuses and periods in display order', () => {
    expect(getActiveFilters(query)).toEqual([
      { key: 'search', value: 'zee & co', label: 'zee & co' },
      { key: 'status', value: 'Published', label: 'Published' },
      { key: 'status', value: 'OnHold', label: 'On hold' },
      { key: 'last-updated', value: 'LastMonth', label: 'In the last month' },
      { key: 'last-updated', value: 'LastYear', label: 'In the last year' },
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

  it('removes only the filter of the matching kind', () => {
    const remaining = getActiveFilters(query).filter((filter) => filter.value !== 'LastMonth')

    expect(buildQueryFromFilters(remaining, query)).toEqual({
      ...query,
      lastUpdated: ['LastYear'],
    })
  })

  it('clears all displayed filters when none remain', () => {
    expect(buildQueryFromFilters([], query)).toEqual({
      ...query,
      search: undefined,
      displayStatus: [],
      lastUpdated: [],
    })
  })
})

describe('all records query serialization', () => {
  it('encodes search text and preserves repeated values and all query settings', () => {
    const original = structuredClone(query)
    const params = convertQueryToSearchParams(query)

    expect(params.toString()).toContain('search=zee+%26+co')
    expect(params.getAll('displayStatus')).toEqual(['Published', 'OnHold'])
    expect(params.getAll('lastUpdated')).toEqual(['LastMonth', 'LastYear'])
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
        lastUpdated: [],
      }).toString(),
    ).toBe('')
  })

  it('round trips a fully populated query', () => {
    const params = convertQueryToSearchParams(query)

    expect(
      parseQueryFromSearchParams({
        ...Object.fromEntries(params),
        displayStatus: params.getAll('displayStatus'),
        lastUpdated: params.getAll('lastUpdated'),
      }),
    ).toEqual(query)
  })
})
