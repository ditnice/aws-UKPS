import { render, screen } from '@testing-library/react'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { getAllRecords } from '@/client/generated'
import { fakePaginatedResponseDtoOfAllRecordsItemDto } from '@/client/generated/@faker-js/faker.gen'
import { redirect } from '@/test-utils/nextNavigation'

import { AllRecordsQuery } from '../_lib/allRecordsQuery'

import { AllRecordsFetch } from './AllRecordsFetch'

vi.mock('@/client/generated', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/client/generated')>()

  return {
    ...actual,
    getAllRecords: vi.fn(),
  }
})

vi.mock('@/client/server-api', () => ({
  createServerApiClient: vi.fn(() => Promise.resolve({})),
}))

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

const query: AllRecordsQuery = {
  search: 'zee',
  displayStatus: ['Published'],
  watchlist: ['OnWatchlist'],
  sortBy: 'LastUpdated',
  sortDirection: 'Descending',
  pageSize: 10,
}

function mockRecords(page: number, totalCount: number, pageSize = 10) {
  vi.mocked(getAllRecords).mockResolvedValue({
    data: {
      ...fakePaginatedResponseDtoOfAllRecordsItemDto(),
      items: [],
      page,
      pageSize,
      totalCount,
    },
    error: undefined,
  } as never)
}

async function renderFetch(pageQuery: AllRecordsQuery = { ...query, page: 1 }) {
  render(await AllRecordsFetch({ query: pageQuery, children: () => <p>the table</p> }))
}

beforeEach(() => {
  vi.clearAllMocks()
})

describe('AllRecordsFetch', () => {
  it('renders the children when the page is within the results', async () => {
    mockRecords(2, 11)

    await renderFetch({ ...query, page: 2 })

    expect(screen.getByText('the table')).toBeVisible()
    expect(redirect).not.toHaveBeenCalled()
  })

  it('redirects to the last page, keeping the filters and sort, when the page is past the end', async () => {
    mockRecords(2, 10)

    await expect(renderFetch({ ...query, page: 2 })).rejects.toThrow('NEXT_REDIRECT')

    const [url] = vi.mocked(redirect).mock.calls[0]
    const searchParams = new URLSearchParams(url.replace(/^\?/, ''))
    expect(searchParams.get('page')).toBe('1')
    expect(searchParams.get('search')).toBe('zee')
    expect(searchParams.getAll('displayStatus')).toEqual(['Published'])
    expect(searchParams.getAll('watchlist')).toEqual(['OnWatchlist'])
    expect(searchParams.get('sortBy')).toBe('LastUpdated')
    expect(searchParams.get('sortDirection')).toBe('Descending')
    expect(searchParams.get('pageSize')).toBe('10')
  })

  it('redirects to the last page when the page is far past the end', async () => {
    mockRecords(99, 25)

    await expect(renderFetch({ ...query, page: 99 })).rejects.toThrow('NEXT_REDIRECT')

    const [url] = vi.mocked(redirect).mock.calls[0]
    expect(new URLSearchParams(url.replace(/^\?/, '')).get('page')).toBe('3')
  })

  it('redirects to page 1, not page 0, when there are no results', async () => {
    mockRecords(2, 0)

    await expect(renderFetch({ ...query, page: 2 })).rejects.toThrow('NEXT_REDIRECT')

    const [url] = vi.mocked(redirect).mock.calls[0]
    expect(new URLSearchParams(url.replace(/^\?/, '')).get('page')).toBe('1')
  })

  it('renders the children without redirecting when there are no results on page 1', async () => {
    mockRecords(1, 0)

    await renderFetch()

    expect(screen.getByText('the table')).toBeVisible()
    expect(redirect).not.toHaveBeenCalled()
  })

  it('shows an error and does not redirect when the records cannot be loaded', async () => {
    vi.mocked(getAllRecords).mockResolvedValue({ data: undefined, error: {} } as never)

    await renderFetch()

    expect(screen.getByRole('alert')).toHaveTextContent(
      'There was a problem retrieving the View all records page.',
    )
    expect(redirect).not.toHaveBeenCalled()
  })
})
