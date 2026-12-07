import { z } from 'zod'

import { OrganisationRegistrationType } from '@/client/generated'
import { createSessionStorageStore } from '@/lib/sessionStorageStore'

/** The registration types in the order offered, with the values the API takes. */
export const organisationTypes = [
  {
    value: OrganisationRegistrationType.TREATMENT_MEDICINES,
    label: 'Treatment medicines organisation',
  },
  {
    value: OrganisationRegistrationType.PREVENTATIVE_VACCINES,
    label: 'Preventative vaccines organisation',
  },
  {
    value: OrganisationRegistrationType.TREATMENT_MEDICINES_AND_PREVENTATIVE_VACCINES,
    label: 'Treatment medicines and preventative vaccines organisation',
  },
  {
    value: OrganisationRegistrationType.HORIZON_SCANNING,
    label: 'Horizon scanning organisation',
  },
  {
    value: OrganisationRegistrationType.STRATEGIC_REPORTING,
    label: 'Strategic reporting organisation',
  },
] as const

export type OrganisationTypeValue = OrganisationRegistrationType

const registrationAnswersSchema = z.object({
  organisationType: z.enum(OrganisationRegistrationType).optional(),
  organisationName: z.string().optional(),
  headOfficeAddress: z.string().optional(),
  headOfficeEmail: z.string().optional(),
  headOfficePhone: z.string().optional(),
  signingAuthorityName: z.string().optional(),
  signingAuthorityRole: z.string().optional(),
  signingAuthorityEmail: z.string().optional(),
  championFullName: z.string().optional(),
  championEmail: z.string().optional(),
  championPhone: z.string().optional(),
})

/** The answers given so far in the organisation registration journey. */
export type RegistrationAnswers = z.infer<typeof registrationAnswersSchema>

export const registrationAnswersStorageKey = 'organisationRegistration:v1'

// Created once at module level so useSyncExternalStore receives stable
// subscribe/getSnapshot references and the snapshot cache survives re-renders.
const registrationAnswersStore = createSessionStorageStore<RegistrationAnswers>(
  registrationAnswersStorageKey,
  {
    validate: (value): value is RegistrationAnswers =>
      registrationAnswersSchema.safeParse(value).success,
  },
)

/**
 * The saved answers, or `undefined` until the page is running in the browser and they have been
 * read. Empty when none are saved.
 */
export function useRegistrationAnswers(): RegistrationAnswers | undefined {
  const state = registrationAnswersStore.useStore()
  if (state.status === 'loading') return undefined
  return state.status === 'ready' ? state.data : {}
}

/** Forgets every answer, once the registration has been sent. */
export function clearRegistrationAnswers(): void {
  registrationAnswersStore.clear()
}

/** Adds these answers to those already saved. Returns false when the browser blocks storage. */
export function saveRegistrationAnswers(answers: RegistrationAnswers): boolean {
  const current = registrationAnswersStore.getSnapshot()
  const saved = current.status === 'ready' ? current.data : {}
  return registrationAnswersStore.set({ ...saved, ...answers })
}
