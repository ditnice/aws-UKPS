import { organisationRegistrationTypeLabels } from '@/app/portal/_lib/organisationRegistrationTypes'
import type { OrganisationRegistrationType } from '@/client/generated/types.gen'
import { createSessionStorageStore } from '@/lib/sessionStorageStore'

const isOrganisationRegistrationType = (value: unknown): value is OrganisationRegistrationType =>
  typeof value === 'string' &&
  Object.prototype.hasOwnProperty.call(organisationRegistrationTypeLabels, value)

export const createChangeOrganisationTypeStore = (registrationId: number) =>
  createSessionStorageStore<OrganisationRegistrationType>(
    `change-organisation-type-${registrationId}`,
    {
      validate: isOrganisationRegistrationType,
    },
  )
