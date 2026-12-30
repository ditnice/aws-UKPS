import type { OrganisationRegistrationType } from '@/client/generated/types.gen'

export const organisationRegistrationTypeLabels: Record<OrganisationRegistrationType, string> = {
  TreatmentMedicines: 'treatment medicines',
  PreventativeVaccines: 'preventative vaccines',
  TreatmentMedicinesAndPreventativeVaccines: 'treatment medicines and preventative vaccines',
  HorizonScanning: 'horizon scanning',
  StrategicReporting: 'strategic reporting',
}
