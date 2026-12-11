import type { ProblemDetails } from '@/client/generated/types.gen'

// Matches the ProblemDetails type the API returns; other 409s from setup-sms-mfa mean something else.
const PHONE_NUMBER_ALREADY_VERIFIED_TYPE = 'phone-number-already-verified'

export const phoneNumberAlreadyVerifiedMessage =
  'Your account already has a verified phone number. Sign in using a security code sent to that number, or contact UKPS support to change it.'

export const isPhoneNumberAlreadyVerified = ({
  status,
  error,
}: {
  status: number | undefined
  error: ProblemDetails
}) => status === 409 && error.type === PHONE_NUMBER_ALREADY_VERIFIED_TYPE
