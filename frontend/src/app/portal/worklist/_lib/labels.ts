import { GetQaWorklistSortValue, QaRecordType } from '@/client/generated'
import { TagColour } from '@/components/Tag/Tag'

export const qaRecordTypeLabels: Record<QaRecordType, string> = {
  New: 'New',
  Updated: 'Updated',
}

export const qaRecordTypeTagColours: Record<QaRecordType, TagColour> = {
  New: 'yellow',
  Updated: 'blue',
}

export type WorklistTableHeaderKey =
  'id' | 'organisation' | 'generic-names' | 'submitted-to-qa' | 'record-type' | 'actions'
export type WorklistTableHeader = {
  key: WorklistTableHeaderKey
  label: string
  sortColumn: GetQaWorklistSortValue | null
}
export const worklistTableHeaders: WorklistTableHeader[] = [
  { key: 'id', label: 'ID', sortColumn: 'Id' },
  { key: 'organisation', label: 'Organisation', sortColumn: 'Organisation' },
  { key: 'generic-names', label: 'Generic names', sortColumn: 'GenericNames' },
  { key: 'submitted-to-qa', label: 'Submitted to QA', sortColumn: 'SubmittedToQa' },
  { key: 'record-type', label: 'Record type', sortColumn: 'QaRecordType' },
  { key: 'actions', label: 'Action', sortColumn: null },
] as const
