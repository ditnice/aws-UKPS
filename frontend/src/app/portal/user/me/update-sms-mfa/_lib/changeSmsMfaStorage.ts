import { createSessionStorageStore } from '@/lib/sessionStorageStore'

export const changeSmsMfaStorage = createSessionStorageStore<{ phoneNumber: string }>(
  'changeSmsMfa',
)
