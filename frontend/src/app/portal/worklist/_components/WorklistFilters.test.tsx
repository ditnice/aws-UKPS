import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { navigationState, router } from '@/test-utils/nextNavigation'
import { fillInput } from '@/test-utils/userInteractions'

import WorklistFilters from './WorklistFilters'

import type { WorklistQuery } from '../_lib/worklistQuery'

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
    render(<WorklistFilters query={{}} />)

    expect(screen.getByRole('textbox', { name: 'Search records' })).toHaveValue('')
    for (const checkbox of screen.getAllByRole('checkbox')) {
      expect(checkbox).not.toBeChecked()
    }
  })

  it('reflects the selected record type and initial search text', () => {
    render(<WorklistFilters query={query} />)

    expect(screen.getByRole('textbox', { name: 'Search records' })).toHaveValue('zee')
    expect(screen.getByRole('checkbox', { name: 'New' })).toBeChecked()
    expect(screen.getByRole('checkbox', { name: 'Updated' })).not.toBeChecked()
  })

  it('shows the number of active filters in the heading', () => {
    render(<WorklistFilters query={query} />)

    expect(screen.getByText('Filter (2 active)')).toBeVisible()
  })

  it('adds a record type, retaining the search and sorting and resetting the page', async () => {
    const original = structuredClone(query)
    render(<WorklistFilters query={query} />)

    await user.click(screen.getByRole('checkbox', { name: 'Updated' }))

    expectNavigation({ ...query, qaRecordType: ['New', 'Updated'], page: 1 })
    expect(query).toEqual(original)
  })

  it('removes only the unchecked record type', async () => {
    render(<WorklistFilters query={{ ...query, qaRecordType: ['New', 'Updated'] }} />)

    await user.click(screen.getByRole('checkbox', { name: 'New' }))

    expectNavigation({ ...query, qaRecordType: ['Updated'], page: 1 })
  })

  it('starts a new record type selection when none exists', async () => {
    render(<WorklistFilters query={{}} />)

    await user.click(screen.getByRole('checkbox', { name: 'Updated' }))

    expectNavigation({ qaRecordType: ['Updated'], page: 1 })
  })

  it('removes the last record type from the URL when it is unchecked', async () => {
    render(<WorklistFilters query={{ qaRecordType: ['New'] }} />)

    await user.click(screen.getByRole('checkbox', { name: 'New' }))

    expectNavigation({ page: 1 })
  })

  it('trims and encodes search text without losing the other query settings', async () => {
    render(<WorklistFilters query={query} />)

    await fillInput(user, screen.getByRole('textbox', { name: 'Search records' }), '  zee & co  ')
    await user.click(screen.getByRole('button', { name: 'Search' }))

    expectNavigation({ ...query, search: 'zee & co', page: 1 })
  })
})
