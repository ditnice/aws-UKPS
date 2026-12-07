import { z } from 'zod'

import { createSessionStorageStore } from '@/app/(public)/auth/sign-up/_lib/sessionStorageStore'

export const signInMfaSetupStorageKey = 'signInMfaSetup:v1'

export const signInMfaSetupSchema = z.object({
  username: z.string().min(1),
  authenticationSession: z.string().min(1),
  otpAuthUri: z.url(),
  returnTo: z.string().optional(),
})

export type SignInMfaSetup = z.infer<typeof signInMfaSetupSchema>

const isValidSignInMfaSetup = (value: unknown): value is SignInMfaSetup =>
  signInMfaSetupSchema.safeParse(value).success

// Created once at module level so useSyncExternalStore receives stable
// subscribe/getSnapshot references and the snapshot cache survives re-renders.
const signInMfaSetupStore = createSessionStorageStore<SignInMfaSetup>(signInMfaSetupStorageKey, {
  validate: isValidSignInMfaSetup,
})

export const useSignInMfaSetupStore = () => signInMfaSetupStore.useStore()
