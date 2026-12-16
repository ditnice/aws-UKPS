import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { navigationState, router } from '@/test-utils/nextNavigation'
import { fillInput } from '@/test-utils/userInteractions'

import { convertQueryToSearchParams, AllRecordsQuery } from '../_lib/allRecordsQuery'

import AllRecordsFilters from './AllRecordsFilters'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

let user: ReturnType<typeof userEvent.setup>

beforeEach(() => {
  user = userEvent.setup()
  navigationState.pathname = '/portal/all-records'
})

const query: AllRecordsQuery = {
  search: 'zee',
  displayStatus: ['Published'],
  lastUpdated: 'LastMonth',
  watchlist: ['OnWatchlist'],
  page: 3,
  pageSize: 25,
  sortBy: 'Company',
  sortDirection: 'Ascending',
}

// The filters read the current URL, so it must match the query the page would have parsed from it.
function renderFilters(filtersQuery: AllRecordsQuery) {
  navigationState.searchParams = convertQueryToSearchParams(filtersQuery)
  return render(<AllRecordsFilters query={filtersQuery} />)
}

function expectNavigation(expected: AllRecordsQuery) {
  expect(router.push).toHaveBeenCalledOnce()
  const [href, options] = router.push.mock.calls[0]
  const url = new URL(href, 'https://example.test')
  expect(url.pathname).toBe('/portal/all-records')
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

describe('AllRecordsFilters', () => {
  it('renders no selections or search text for an empty query', () => {
    renderFilters({})

    expect(screen.getByRole('textbox', { name: 'Search records' })).toHaveValue('')
    for (const checkbox of screen.getAllByRole('checkbox')) {
      expect(checkbox).not.toBeChecked()
    }
  })

  it('offers the three visible statuses, the two watchlist options and the three last updated periods', () => {
    renderFilters({})

    expect(
      screen.getAllByRole('checkbox').map((checkbox) => checkbox.getAttribute('value')),
    ).toEqual([
      'Published',
      'OnHold',
      'Archived',
      'OnWatchlist',
      'NotOnWatchlist',
      'LastMonth',
      'LastSixMonths',
      'LastYear',
    ])
    expect(screen.getByRole('checkbox', { name: 'On hold' })).toBeInTheDocument()
    expect(screen.getByRole('checkbox', { name: 'On watchlist' })).toBeInTheDocument()
    expect(screen.getByRole('checkbox', { name: 'Not on watchlist' })).toBeInTheDocument()
    expect(screen.getByRole('checkbox', { name: 'In the last 6 months' })).toBeInTheDocument()
  })

  it('reflects the selected filters and initial search text', () => {
    renderFilters(query)

    expect(screen.getByRole('textbox', { name: 'Search records' })).toHaveValue('zee')
    expect(screen.getByRole('checkbox', { name: 'Published' })).toBeChecked()
    expect(screen.getByRole('checkbox', { name: 'On hold' })).not.toBeChecked()
    expect(screen.getByRole('checkbox', { name: 'On watchlist' })).toBeChecked()
    expect(screen.getByRole('checkbox', { name: 'Not on watchlist' })).not.toBeChecked()
    expect(screen.getByRole('checkbox', { name: 'In the last month' })).toBeChecked()
    expect(screen.getByRole('checkbox', { name: 'In the last year' })).not.toBeChecked()
  })

  it('shows the number of active filters in the heading', () => {
    renderFilters(query)

    expect(screen.getByText('Filter (4 active)')).toBeVisible()
  })

  it('adds a status, retaining the other filters and sorting and resetting the page', async () => {
    const original = structuredClone(query)
    renderFilters(query)

    await user.click(screen.getByRole('checkbox', { name: 'On hold' }))

    expectNavigation({ ...query, displayStatus: ['Published', 'OnHold'], page: 1 })
    expect(query).toEqual(original)
  })

  it('removes only the unchecked status', async () => {
    renderFilters({ ...query, displayStatus: ['Published', 'OnHold'] })

    await user.click(screen.getByRole('checkbox', { name: 'Published' }))

    expectNavigation({ ...query, displayStatus: ['OnHold'], page: 1 })
  })

  it('adds a watchlist option, retaining the other filters and resetting the page', async () => {
    renderFilters(query)

    await user.click(screen.getByRole('checkbox', { name: 'Not on watchlist' }))

    expectNavigation({ ...query, watchlist: ['OnWatchlist', 'NotOnWatchlist'], page: 1 })
  })

  it('removes only the unchecked watchlist option', async () => {
    renderFilters({ ...query, watchlist: ['OnWatchlist', 'NotOnWatchlist'] })

    await user.click(screen.getByRole('checkbox', { name: 'On watchlist' }))

    expectNavigation({ ...query, watchlist: ['NotOnWatchlist'], page: 1 })
  })

  it('removes the watchlist from the URL when its last option is unchecked', async () => {
    renderFilters({ watchlist: ['OnWatchlist'] })

    await user.click(screen.getByRole('checkbox', { name: 'On watchlist' }))

    expectNavigation({ page: 1 })
  })

  it('replaces the selected last updated period with the one chosen, keeping the statuses', async () => {
    renderFilters(query)

    await user.click(screen.getByRole('checkbox', { name: 'In the last year' }))

    expectNavigation({ ...query, lastUpdated: 'LastYear', page: 1 })
  })

  it('selects a last updated period when none is selected', async () => {
    renderFilters({})

    await user.click(screen.getByRole('checkbox', { name: 'In the last 6 months' }))

    expectNavigation({ lastUpdated: 'LastSixMonths', page: 1 })
  })

  it('removes the last updated period from the URL when it is unchecked', async () => {
    renderFilters(query)

    await user.click(screen.getByRole('checkbox', { name: 'In the last month' }))

    expectNavigation({ ...query, lastUpdated: undefined, page: 1 })
  })

  it('shows only the chosen last updated period as checked', () => {
    renderFilters({ lastUpdated: 'LastSixMonths' })

    expect(screen.getByRole('checkbox', { name: 'In the last 6 months' })).toBeChecked()
    expect(screen.getByRole('checkbox', { name: 'In the last month' })).not.toBeChecked()
    expect(screen.getByRole('checkbox', { name: 'In the last year' })).not.toBeChecked()
  })

  it('starts a new status selection when none exists', async () => {
    renderFilters({})

    await user.click(screen.getByRole('checkbox', { name: 'Archived' }))

    expectNavigation({ displayStatus: ['Archived'], page: 1 })
  })

  it('removes the last status from the URL when it is unchecked', async () => {
    renderFilters({ displayStatus: ['Published'] })

    await user.click(screen.getByRole('checkbox', { name: 'Published' }))

    expectNavigation({ page: 1 })
  })

  it('keeps an earlier change that has not landed yet when another is made', async () => {
    renderFilters({})

    // The mocked router never updates searchParams, as if both clicks beat the first navigation.
    await user.click(screen.getByRole('checkbox', { name: 'On hold' }))
    await user.click(screen.getByRole('checkbox', { name: 'In the last month' }))

    expect(router.push).toHaveBeenCalledTimes(2)
    const url = new URL(router.push.mock.calls[1][0], 'https://example.test')
    expect(url.searchParams.getAll('displayStatus')).toEqual(['OnHold'])
    expect(url.searchParams.getAll('lastUpdated')).toEqual(['LastMonth'])
  })

  it('clears the search box when the search is removed from the query', () => {
    const { rerender } = renderFilters(query)
    expect(screen.getByRole('textbox', { name: 'Search records' })).toHaveValue('zee')

    rerender(<AllRecordsFilters query={{ ...query, search: undefined }} />)

    expect(screen.getByRole('textbox', { name: 'Search records' })).toHaveValue('')
  })

  it('trims and encodes search text without losing the other query settings', async () => {
    renderFilters(query)

    await fillInput(user, screen.getByRole('textbox', { name: 'Search records' }), '  zee & co  ')
    await user.click(screen.getByRole('button', { name: 'Search' }))

    expectNavigation({ ...query, search: 'zee & co', page: 1 })
  })
})
