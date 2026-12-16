import { render, screen } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'

import type { RecordDisplayStatus, RecordListItemDto, RecordType } from '@/client/generated'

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

const renderTable = async (
  displayStatus: RecordDisplayStatus,
  canManageRecords = true,
  recordType: RecordType = 'Medicine',
) => {
  render(
    await RecordsTable({
      organisationId: 2,
      data: {
        items: [{ ...record, displayStatus, recordType }],
        totalCount: 1,
        page: 1,
        pageSize: 10,
      },
      query: { page: 1, pageSize: 10 },
      canManageRecords,
    }),
  )
}

const viewRecordHref = '/portal/organisations/2/records/7?recordType=Medicine'
const taskListRecordHref = '/portal/records/7/task-list'

const expectRecordAction = (action: 'View' | 'Manage', href = viewRecordHref) => {
  expect(screen.getByRole('link', { name: new RegExp(`^${action}\\s*record 7$`) })).toHaveAttribute(
    'href',
    href,
  )
}

describe('RecordsTable', () => {
  it.each<[RecordDisplayStatus, 'View' | 'Manage', string]>([
    ['Draft', 'Manage', taskListRecordHref],
    ['Published', 'Manage', viewRecordHref],
    ['OnHold', 'Manage', viewRecordHref],
    ['QAReview', 'View', viewRecordHref],
    ['Archived', 'View', viewRecordHref],
  ])('shows the %s record action as %s linking to %s', async (displayStatus, action, href) => {
    await renderTable(displayStatus)

    expectRecordAction(action, href)
  })

  it('links a draft vaccine to the view record page as it has no task list yet', async () => {
    await renderTable('Draft', true, 'Vaccine')

    expectRecordAction('Manage', '/portal/organisations/2/records/7?recordType=Vaccine')
  })

  it.each<RecordDisplayStatus>(['Draft', 'Published', 'OnHold', 'QAReview', 'Archived'])(
    'shows the %s record action as View when the user cannot manage records',
    async (displayStatus) => {
      await renderTable(displayStatus, false)

      expectRecordAction('View')
    },
  )
})
