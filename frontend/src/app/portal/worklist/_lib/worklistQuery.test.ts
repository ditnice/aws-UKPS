import { describe, expect, it } from 'vitest'

import {
  buildQueryFromFilters,
  convertQueryToSearchParams,
  getActiveFilters,
  parseQueryFromSearchParams,
} from './worklistQuery'

import type { WorklistQuery } from './worklistQuery'

const query: WorklistQuery = {
  search: 'zee & co',
  qaRecordType: ['New', 'Updated'],
  page: 3,
  pageSize: 25,
  sortBy: 'Organisation',
  sortDirection: 'Ascending',
}

describe('worklist query parsing', () => {
  it('shows the newest submission first when search params are absent', () => {
    expect(parseQueryFromSearchParams({})).toEqual({
      search: undefined,
      qaRecordType: [],
      page: 1,
      pageSize: 10,
      sortBy: 'SubmittedToQa',
      sortDirection: 'Descending',
    })
  })

  it('parses repeated filters, pagination and sorting without changing the input', () => {
    const params = {
      search: query.search,
      qaRecordType: ['New', 'Updated'],
      page: '3',
      pageSize: '25',
      sortBy: 'Organisation',
      sortDirection: 'Ascending',
    }
    const original = structuredClone(params)

    expect(parseQueryFromSearchParams(params)).toEqual(query)
    expect(params).toEqual(original)
  })

  it('accepts a single record type', () => {
    expect(parseQueryFromSearchParams({ qaRecordType: 'Updated' }).qaRecordType).toEqual([
      'Updated',
    ])
  })

  it('discards unknown and incorrectly cased values', () => {
    expect(
      parseQueryFromSearchParams({
        qaRecordType: ['unknown', 'New', 'updated'],
        sortBy: 'unknown',
        sortDirection: 'ascending',
        page: '-1',
        pageSize: '20',
      }),
    ).toMatchObject({
      qaRecordType: ['New'],
      sortBy: 'SubmittedToQa',
      sortDirection: 'Descending',
      page: 1,
      pageSize: 10,
    })
  })

  it.each(['Id', 'Organisation', 'GenericNames', 'SubmittedToQa', 'QaRecordType'])(
    'accepts the %s sort column',
    (sortBy) => {
      expect(parseQueryFromSearchParams({ sortBy }).sortBy).toBe(sortBy)
    },
  )
})

describe('active worklist filters', () => {
  it('returns no active filters for absent or empty values', () => {
    expect(getActiveFilters({})).toEqual([])
    expect(getActiveFilters({ search: '', qaRecordType: [] })).toEqual([])
  })

  it('labels the search and record types in display order', () => {
    expect(getActiveFilters(query)).toEqual([
      { key: 'search', value: 'zee & co', label: 'zee & co' },
      { key: 'record-type', value: 'New', label: 'New' },
      { key: 'record-type', value: 'Updated', label: 'Updated' },
    ])
  })

  it('rebuilds the remaining filters while preserving sorting and pagination', () => {
    const original = structuredClone(query)
    const remaining = getActiveFilters(query).filter((filter) => filter.value !== 'New')

    expect(buildQueryFromFilters(remaining, query)).toEqual({
      ...query,
      qaRecordType: ['Updated'],
    })
    expect(query).toEqual(original)
  })

  it('clears all displayed filters when none remain', () => {
    expect(buildQueryFromFilters([], query)).toEqual({
      ...query,
      search: undefined,
      qaRecordType: [],
    })
  })
})

describe('worklist query serialization', () => {
  it('encodes search text and preserves repeated values and all query settings', () => {
    const original = structuredClone(query)
    const params = convertQueryToSearchParams(query)

    expect(params.toString()).toContain('search=zee+%26+co')
    expect(params.getAll('qaRecordType')).toEqual(['New', 'Updated'])
    expect(params.get('page')).toBe('3')
    expect(params.get('pageSize')).toBe('25')
    expect(params.get('sortBy')).toBe('Organisation')
    expect(params.get('sortDirection')).toBe('Ascending')
    expect(query).toEqual(original)
  })

  it('omits absent values and empty arrays', () => {
    expect(convertQueryToSearchParams({ search: undefined, qaRecordType: [] }).toString()).toBe('')
  })

  it('round trips a fully populated query', () => {
    const params = convertQueryToSearchParams(query)

    expect(
      parseQueryFromSearchParams({
        ...Object.fromEntries(params),
        qaRecordType: params.getAll('qaRecordType'),
      }),
    ).toEqual(query)
  })
})
