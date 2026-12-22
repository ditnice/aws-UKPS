import { render, screen, within } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'

import type { AllRecordsItemDto } from '@/client/generated'

import AllRecordsTable from './AllRecordsTable'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))
vi.mock('../_actions/updateWatchlistAction', () => ({ updateWatchlistAction: vi.fn() }))

const record: AllRecordsItemDto = {
  id: 7,
  organisationName: 'Zeezapin Direct',
  indication: 'Cystic fibrosis in adults',
  genericNames: ['Nirmatrelvir', 'Ritonavir'],
  ukLicenceDate: '2026-Q4',
  lastUpdatedAt: '2026-09-01T10:00:00Z',
  displayStatus: 'Published',
  isOnWatchlist: false,
  contactEmail: 'contact@example.com',
}

const renderTable = (item: Partial<AllRecordsItemDto> = {}) =>
  render(
    <AllRecordsTable
      data={{ items: [{ ...record, ...item }], totalCount: 1, page: 1, pageSize: 10 }}
      query={{ page: 1, pageSize: 10 }}
    />,
  )

describe('AllRecordsTable', () => {
  it('shows the columns in the order of the design', () => {
    renderTable()

    expect(screen.getAllByRole('columnheader').map((header) => header.textContent?.trim())).toEqual(
      [
        'ID',
        'Company',
        'Indication',
        'Generic names',
        'UK licensing date',
        'Last updated',
        'Status',
        'Action',
      ],
    )
  })

  it('shows the details of a record in its row', () => {
    renderTable()

    const row = screen.getByRole('row', { name: /Zeezapin Direct/ })
    expect(within(row).getByText('Zeezapin Direct')).toBeInTheDocument()
    expect(within(row).getByText('Cystic fibrosis in adults')).toBeInTheDocument()
    expect(within(row).getByText('Nirmatrelvir, Ritonavir')).toBeInTheDocument()
    expect(within(row).getByText('01/09/2026')).toBeInTheDocument()
    expect(within(row).getByText('Published')).toBeInTheDocument()
  })

  it('links the record ID to the record page', () => {
    renderTable()

    expect(screen.getByRole('link', { name: '7' })).toHaveAttribute('href', '/portal/all-records/7')
  })

  it('links each record to its timeline, naming the record for screen readers', () => {
    renderTable()

    // The accessible name is computed without the space inside the hidden span, so allow none.
    const link = screen.getByRole('link', { name: /^View timeline\s*for record 7$/ })
    expect(link).toHaveAttribute('href', '/portal/all-records/7/timeline')
    expect(within(link).getByText('for record 7')).toHaveClass('visually-hidden')
  })

  it('offers to add a record that is not on the watchlist, naming the record', () => {
    renderTable({ isOnWatchlist: false })

    expect(
      screen.getByRole('button', { name: /^Add to watchlist\s*for record 7$/ }),
    ).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Remove from watchlist/ })).not.toBeInTheDocument()
  })

  it('offers to remove a record that is on the watchlist, naming the record', () => {
    renderTable({ isOnWatchlist: true })

    expect(
      screen.getByRole('button', { name: /^Remove from watchlist\s*for record 7$/ }),
    ).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Add to watchlist/ })).not.toBeInTheDocument()
  })

  it('links Email to the contact address, naming the record for screen readers', () => {
    renderTable()

    const link = screen.getByRole('link', { name: /^Email\s*contact for record 7$/ })
    expect(link).toHaveAttribute('href', `mailto:${record.contactEmail}`)
    expect(within(link).getByText('contact for record 7')).toHaveClass('visually-hidden')
  })

  it('shows no Email link when the record has no contact address', () => {
    renderTable({ contactEmail: null })

    expect(screen.queryByRole('link', { name: /^Email/ })).not.toBeInTheDocument()
  })

  it.each([
    ['2026-Q4', 'Q4 2026 (estimated)'],
    ['2026-03', 'March 2026 (estimated)'],
    ['2026-09-16', '16 September 2026'],
  ])('shows the licence date %s as %s', (ukLicenceDate, expected) => {
    renderTable({ ukLicenceDate })

    expect(screen.getByRole('cell', { name: expected })).toBeInTheDocument()
  })

  it('shows no licence date when none has been entered', () => {
    renderTable({ ukLicenceDate: null })

    expect(screen.queryByText(/\(estimated\)/)).not.toBeInTheDocument()
  })

  it.each([
    ['OnHold', 'On hold'],
    ['Archived', 'Archived'],
  ] as const)('shows a %s record with the status %s', (displayStatus, label) => {
    renderTable({ displayStatus })

    expect(screen.getByText(label)).toBeInTheDocument()
  })

  it('shows a message when there are no records', () => {
    render(
      <AllRecordsTable
        data={{ items: [], totalCount: 0, page: 1, pageSize: 10 }}
        query={{ page: 1, pageSize: 10 }}
      />,
    )

    expect(screen.getByText('No records found')).toBeInTheDocument()
  })
})
