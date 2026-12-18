import type { GetUsersQuerySortValue, UserOrgStatus, UserRole } from '@/client/generated/types.gen'
import type { TagColour } from '@/components/Tag/Tag'

export type OrganisationUserTableHeaderKey = 'email' | 'role' | 'status' | 'lastActive' | 'actions'
export type OrganisationUserTableHeader = {
  key: OrganisationUserTableHeaderKey
  label: string
  sortColumn: GetUsersQuerySortValue | null
}
export const organisationUserTableHeaders: OrganisationUserTableHeader[] = [
  { key: 'email', label: 'Email Address', sortColumn: 'Email' },
  { key: 'role', label: 'Role', sortColumn: 'Role' },
  { key: 'status', label: 'Status', sortColumn: 'Status' },
  { key: 'lastActive', label: 'Last Active', sortColumn: 'LastActive' },
  { key: 'actions', label: 'Actions', sortColumn: null },
] as const

export const roleLabels: Record<UserRole, string> = {
  Champion: 'Champion user',
  Standard: 'Standard user',
  Super: 'Super user',
}

export const statusLabels: Record<UserOrgStatus, string> = {
  Active: 'Active',
  ApprovedPendingSignature: 'Approved, pending signature',
  AwaitingSetup: 'Pending',
  Deactivated: 'Deactivated',
  Inactive: 'Inactive',
  Rejected: 'Rejected',
  RequestedAccess: 'Requested',
  Removed: 'Removed',
}

export const statusTagColours: Record<UserOrgStatus, TagColour> = {
  Active: 'green',
  ApprovedPendingSignature: 'blue',
  AwaitingSetup: 'purple',
  Deactivated: 'orange',
  Inactive: 'red',
  Rejected: 'red',
  RequestedAccess: 'yellow',
  Removed: 'magenta',
}

function sortByLabel<T extends string>(values: T[], labels: Record<T, string>): T[] {
  return values.sort((a, b) => labels[a].localeCompare(labels[b], 'en-GB'))
}

// Users never have these statuses: the backend never returns Rejected, and
// ApprovedPendingSignature is only for organisations
const unfilterableStatuses: UserOrgStatus[] = ['Rejected', 'ApprovedPendingSignature']

export const filterableStatuses = sortByLabel(
  (Object.keys(statusLabels) as UserOrgStatus[]).filter(
    (status) => !unfilterableStatuses.includes(status),
  ),
  statusLabels,
)

// Super user is not filterable via this UI
export const filterableRoles = sortByLabel(
  (Object.keys(roleLabels) as UserRole[]).filter((role) => role !== 'Super'),
  roleLabels,
)

export const lastActivePresets = ['week', 'month', '6months', 'year'] as const

export type LastActivePreset = (typeof lastActivePresets)[number]

export const lastActiveLabels: Record<LastActivePreset, string> = {
  week: 'In the last week',
  month: 'In the last month',
  '6months': 'In the last 6 months',
  year: 'In the last year',
}

export const lastActivePresetDays: Record<LastActivePreset, number> = {
  week: 7,
  month: 30,
  '6months': 182,
  year: 365,
}
