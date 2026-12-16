import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { navigationState, router } from '@/test-utils/nextNavigation'
import { fillInput } from '@/test-utils/userInteractions'

import { convertQueryToSearchParams, WorklistQuery } from '../_lib/worklistQuery'

import WorklistFilters from './WorklistFilters'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

let user: ReturnType<typeof userEvent.setup>

beforeEach(() => {
  user = userEvent.setup()
  navigationState.pathname = '/portal/worklist'
})

const query: WorklistQuery = {
  search: 'zee',
  qaRecordType: ['New'],
  page: 3,
  pageSize: 25,
  sortBy: 'Organisation',
  sortDirection: 'Ascending',
}

// The filters read the current URL, so it must match the query the page would have parsed from it.
function renderFilters(filtersQuery: WorklistQuery) {
  navigationState.searchParams = convertQueryToSearchParams(filtersQuery)
  return render(<WorklistFilters query={filtersQuery} />)
}

function expectNavigation(expected: WorklistQuery) {
  expect(router.push).toHaveBeenCalledOnce()
  const [href, options] = router.push.mock.calls[0]
  const url = new URL(href, 'https://example.test')
  expect(url.pathname).toBe('/portal/worklist')
  expect(options).toEqual({ scroll: false })
  const actual = Object.fromEntries(
    [...new Set(url.searchParams.keys())].map((key) => [key, url.searchParams.getAll(key)]),
  )
  const entries = Object.entries(expected)
    .filter(([, value]) => value !== undefined)
    .filter(([, value]) => !Array.isArray(value) || value.length > 0)
    .map(([key, value]) => [key, Array.isArray(value) ? value : [String(value)]])
  expect(actual).toEqual(Object.fromEntries(entries))
}

describe('WorklistFilters', () => {
  it('renders no selections or search text for an empty query', () => {
    renderFilters({})

    expect(screen.getByRole('textbox', { name: 'Search records' })).toHaveValue('')
    for (const checkbox of screen.getAllByRole('checkbox')) {
      expect(checkbox).not.toBeChecked()
    }
  })

  it('reflects the selected record type and initial search text', () => {
    renderFilters(query)

    expect(screen.getByRole('textbox', { name: 'Search records' })).toHaveValue('zee')
    expect(screen.getByRole('checkbox', { name: 'New' })).toBeChecked()
    expect(screen.getByRole('checkbox', { name: 'Updated' })).not.toBeChecked()
  })

  it('shows the number of active filters in the heading', () => {
    renderFilters(query)

    expect(screen.getByText('Filter (2 active)')).toBeVisible()
  })

  it('adds a record type, retaining the search and sorting and resetting the page', async () => {
    const original = structuredClone(query)
    renderFilters(query)

    await user.click(screen.getByRole('checkbox', { name: 'Updated' }))

    expectNavigation({ ...query, qaRecordType: ['New', 'Updated'], page: 1 })
    expect(query).toEqual(original)
  })

  it('removes only the unchecked record type', async () => {
    renderFilters({ ...query, qaRecordType: ['New', 'Updated'] })

    await user.click(screen.getByRole('checkbox', { name: 'New' }))

    expectNavigation({ ...query, qaRecordType: ['Updated'], page: 1 })
  })

  it('starts a new record type selection when none exists', async () => {
    renderFilters({})

    await user.click(screen.getByRole('checkbox', { name: 'Updated' }))

    expectNavigation({ qaRecordType: ['Updated'], page: 1 })
  })

  it('removes the last record type from the URL when it is unchecked', async () => {
    renderFilters({ qaRecordType: ['New'] })

    await user.click(screen.getByRole('checkbox', { name: 'New' }))

    expectNavigation({ page: 1 })
  })

  it('keeps an earlier record type change that has not landed yet when another is made', async () => {
    renderFilters({})

    // The mocked router never updates searchParams, as if both clicks beat the first navigation.
    await user.click(screen.getByRole('checkbox', { name: 'Updated' }))
    await user.click(screen.getByRole('checkbox', { name: 'New' }))

    expect(router.push).toHaveBeenCalledTimes(2)
    const url = new URL(router.push.mock.calls[1][0], 'https://example.test')
    expect(url.searchParams.getAll('qaRecordType')).toEqual(['Updated', 'New'])
  })

  it('clears the search box when the search is removed from the query', () => {
    const { rerender } = renderFilters(query)
    expect(screen.getByRole('textbox', { name: 'Search records' })).toHaveValue('zee')

    rerender(<WorklistFilters query={{ ...query, search: undefined }} />)

    expect(screen.getByRole('textbox', { name: 'Search records' })).toHaveValue('')
  })

  it('trims and encodes search text without losing the other query settings', async () => {
    renderFilters(query)

    await fillInput(user, screen.getByRole('textbox', { name: 'Search records' }), '  zee & co  ')
    await user.click(screen.getByRole('button', { name: 'Search' }))

    expectNavigation({ ...query, search: 'zee & co', page: 1 })
  })
})
