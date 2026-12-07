import { createSessionStorageStore } from '@/app/(public)/auth/sign-up/_lib/sessionStorageStore'

export const addSmsMfaStorage = createSessionStorageStore<{ phoneNumber: string }>('addSmsMfa')
