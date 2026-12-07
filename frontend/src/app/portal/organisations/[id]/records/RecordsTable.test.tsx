import { render, screen } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'

import type { RecordDisplayStatus, RecordListItemDto } from '@/client/generated'

import RecordsTable from './RecordsTable'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

const record: RecordListItemDto = {
  id: 7,
  recordType: 'Medicine',
  recordStatus: 'Published',
  displayStatus: 'Published',
  title: 'Example medicine',
  companyCode: 'ABC',
  nextUpdateDue: null,
}

const renderTable = async (displayStatus: RecordDisplayStatus, canManageRecords = true) => {
  render(
    await RecordsTable({
      organisationId: 2,
      data: { items: [{ ...record, displayStatus }], totalCount: 1, page: 1, pageSize: 10 },
      query: { page: 1, pageSize: 10 },
      canManageRecords,
    }),
  )
}

const expectRecordAction = (action: 'View' | 'Manage') => {
  expect(screen.getByRole('link', { name: new RegExp(`^${action}\\s*record 7$`) })).toHaveAttribute(
    'href',
    '/portal/organisations/2/records/7?recordType=Medicine',
  )
}

describe('RecordsTable', () => {
  it.each<[RecordDisplayStatus, 'View' | 'Manage']>([
    ['Draft', 'Manage'],
    ['Published', 'Manage'],
    ['OnHold', 'Manage'],
    ['QAReview', 'View'],
    ['Archived', 'View'],
  ])('shows the %s record action as %s', async (displayStatus, action) => {
    await renderTable(displayStatus)

    expectRecordAction(action)
  })

  it.each<RecordDisplayStatus>(['Draft', 'Published', 'OnHold', 'QAReview', 'Archived'])(
    'shows the %s record action as View when the user cannot manage records',
    async (displayStatus) => {
      await renderTable(displayStatus, false)

      expectRecordAction('View')
    },
  )
})
