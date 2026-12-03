import { createSessionStorageStore } from '@/app/(public)/auth/sign-up/_lib/sessionStorageStore'

export const changeSmsMfaStorage = createSessionStorageStore<{ phoneNumber: string }>(
  'changeSmsMfa',
)
