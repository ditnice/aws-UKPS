import { GetRecordsQuerySortValue, RecordDisplayStatus, UpdateStatus } from '@/client/generated'
import { TagColour } from '@/components/Tag/Tag'

export const recordStatusLabels: Record<RecordDisplayStatus, string> = {
  Draft: 'Draft',
  QAReview: 'QA review',
  Published: 'Published',
  OnHold: 'On hold',
  Archived: 'Archived',
}

export const recordStatusTagColours: Record<RecordDisplayStatus, TagColour> = {
  Draft: 'blue',
  QAReview: 'yellow',
  Published: 'green',
  OnHold: 'orange',
  Archived: 'grey',
}

// Mirrors the actions the record page offers: see ManageRecordActionBanner, which works from the
// actions the API permits. Keep the two in step if record permissions or the lifecycle change.
export const recordActionLabels: Record<RecordDisplayStatus, 'View' | 'Manage'> = {
  Draft: 'Manage',
  QAReview: 'View',
  Published: 'Manage',
  OnHold: 'Manage',
  Archived: 'View',
}

export const updateStatusLabels: Record<UpdateStatus, string> = {
  Overdue: 'Overdue',
  NotOverdue: 'Not overdue',
}

export type RecordsTableHeaderKey =
  'id' | 'company-code' | 'records-title' | 'record-status' | 'next-update' | 'actions'
export type RecordsTableHeader = {
  key: RecordsTableHeaderKey
  label: string
  sortColumn: GetRecordsQuerySortValue | null
}
export const organisationRecordsTableHeaders: RecordsTableHeader[] = [
  { key: 'id', label: 'ID', sortColumn: 'Id' },
  { key: 'company-code', label: 'Company code', sortColumn: 'CompanyCode' },
  { key: 'records-title', label: 'Record title', sortColumn: 'RecordTitle' },
  { key: 'record-status', label: 'Record status', sortColumn: 'DisplayStatus' },
  { key: 'next-update', label: 'Next update', sortColumn: 'NextUpdateDue' },
  { key: 'actions', label: 'Action', sortColumn: null },
] as const
