import { createSessionStorageStore } from '@/lib/sessionStorageStore'

export const addSmsMfaStorage = createSessionStorageStore<{ phoneNumber: string }>('addSmsMfa')
