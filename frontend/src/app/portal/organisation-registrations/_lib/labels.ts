import { statusLabels } from '@/app/portal/organisations/[id]/_lib/userLabels'
import type {
  GetOrganisationRegistrationsSortValue,
  OrganisationRegistrationType,
  UserOrgStatus,
} from '@/client/generated'

const organisationStatuses = [
  'RequestedAccess',
  'Rejected',
  'ApprovedPendingSignature',
  'AwaitingSetup',
  'Active',
  'Removed',
] as const satisfies readonly UserOrgStatus[]

export type RegistrationStatus = (typeof organisationStatuses)[number]

// An organisation is signed while it awaits setup; a user is only pending.
export const registrationStatusLabels: Record<UserOrgStatus, string> = {
  ...statusLabels,
  AwaitingSetup: 'Signed, awaiting setup',
}

/** The statuses an organisation can have, alphabetically by label. */
export const registrationStatuses: readonly RegistrationStatus[] = [...organisationStatuses].sort(
  (a, b) => registrationStatusLabels[a].localeCompare(registrationStatusLabels[b], 'en-GB'),
)

export const organisationTypeLabels: Record<OrganisationRegistrationType, string> = {
  TreatmentMedicines: 'Treatment medicines',
  PreventativeVaccines: 'Preventative vaccines',
  TreatmentMedicinesAndPreventativeVaccines: 'Treatment medicines and preventative vaccines',
  HorizonScanning: 'Horizon scanning',
  StrategicReporting: 'Strategic reporting',
}

export type RegistrationsTableHeaderKey =
  | 'email'
  | 'champion'
  | 'organisation'
  | 'organisation-type'
  | 'registration-requested'
  | 'status'
  | 'action'
export type RegistrationsTableHeader = {
  key: RegistrationsTableHeaderKey
  label: string
  sortColumn: GetOrganisationRegistrationsSortValue | null
}
export const registrationsTableHeaders: RegistrationsTableHeader[] = [
  { key: 'email', label: 'Email address', sortColumn: 'ChampionEmail' },
  { key: 'champion', label: 'Champion user name', sortColumn: 'ChampionFullName' },
  { key: 'organisation', label: 'Organisation', sortColumn: 'OrganisationName' },
  { key: 'organisation-type', label: 'Organisation type', sortColumn: 'OrganisationType' },
  { key: 'registration-requested', label: 'Registration requested', sortColumn: 'SubmittedAt' },
  { key: 'status', label: 'Registration status', sortColumn: 'Status' },
  { key: 'action', label: 'Action', sortColumn: null },
] as const
