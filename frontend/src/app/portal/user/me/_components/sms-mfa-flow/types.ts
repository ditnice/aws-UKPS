import { createSessionStorageStore } from '@/app/(public)/auth/sign-up/_lib/sessionStorageStore'

export type SmsMfaPhoneNumberStore = ReturnType<
  typeof createSessionStorageStore<{ phoneNumber: string }>
>

export type SmsMfaFlowPaths = {
  enterPhoneNumber: string
  checkYourPhone: string
  requestNewCode: string
}

export type EnterPhoneNumberCopy = {
  heading: string
  intro: string
  submitErrorFallback: string
}
