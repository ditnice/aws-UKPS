import {
  GetAllRecordsSortValue,
  LastUpdatedPeriod,
  RecordDisplayStatus,
  WatchlistFilter,
} from '@/client/generated'

export const visibleStatuses = [
  'Published',
  'OnHold',
  'Archived',
] as const satisfies readonly RecordDisplayStatus[]

export type VisibleStatus = (typeof visibleStatuses)[number]

export const watchlistOptions = [
  'OnWatchlist',
  'NotOnWatchlist',
] as const satisfies readonly WatchlistFilter[]

export const watchlistLabels: Record<WatchlistFilter, string> = {
  OnWatchlist: 'On watchlist',
  NotOnWatchlist: 'Not on watchlist',
}

export const displayStatusLabels: Record<VisibleStatus, string> = {
  Published: 'Published',
  OnHold: 'On hold',
  Archived: 'Archived',
}
export const lastUpdatedLabels: Record<LastUpdatedPeriod, string> = {
  LastMonth: 'In the last month',
  LastSixMonths: 'In the last 6 months',
  LastYear: 'In the last year',
}

export type AllRecordsTableHeaderKey =
  | 'id'
  | 'company'
  | 'indication'
  | 'generic-names'
  | 'uk-licence-date'
  | 'last-updated'
  | 'status'
  | 'actions'
export type AllRecordsTableHeader = {
  key: AllRecordsTableHeaderKey
  label: string
  sortColumn: GetAllRecordsSortValue | null
}
export const allRecordsTableHeaders: AllRecordsTableHeader[] = [
  { key: 'id', label: 'ID', sortColumn: 'Id' },
  { key: 'company', label: 'Company', sortColumn: 'Company' },
  { key: 'indication', label: 'Indication', sortColumn: 'Indication' },
  { key: 'generic-names', label: 'Generic names', sortColumn: 'GenericNames' },
  {
    key: 'uk-licence-date',
    label: 'Estimated UK licensing date',
    sortColumn: 'UkLicenceDate',
  },
  { key: 'last-updated', label: 'Last updated', sortColumn: 'LastUpdated' },
  { key: 'status', label: 'Status', sortColumn: 'Status' },
  { key: 'actions', label: 'Action', sortColumn: null },
] as const
