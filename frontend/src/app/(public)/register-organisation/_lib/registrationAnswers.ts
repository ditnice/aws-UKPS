import { z } from 'zod'

import { createSessionStorageStore } from '@/lib/sessionStorageStore'

export const organisationTypes = [
  { value: 'treatment-medicines', label: 'Treatment medicines organisation' },
  { value: 'preventative-vaccines', label: 'Preventative vaccines organisation' },
  {
    value: 'treatment-medicines-and-preventative-vaccines',
    label: 'Treatment medicines and preventative vaccines organisation',
  },
  { value: 'horizon-scanning', label: 'Horizon scanning organisation' },
  { value: 'strategic-reporting', label: 'Strategic reporting organisation' },
] as const

export type OrganisationTypeValue = (typeof organisationTypes)[number]['value']

const organisationTypeValues = organisationTypes.map((type) => type.value) as [
  OrganisationTypeValue,
  ...OrganisationTypeValue[],
]

const registrationAnswersSchema = z.object({
  organisationType: z.enum(organisationTypeValues).optional(),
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

/** Adds these answers to those already saved. Returns false when the browser blocks storage. */
export function saveRegistrationAnswers(answers: RegistrationAnswers): boolean {
  const current = registrationAnswersStore.getSnapshot()
  const saved = current.status === 'ready' ? current.data : {}
  return registrationAnswersStore.set({ ...saved, ...answers })
}
