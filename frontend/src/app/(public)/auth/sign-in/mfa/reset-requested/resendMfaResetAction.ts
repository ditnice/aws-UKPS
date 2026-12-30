'use server'

import { type MfaResetRequestResult, sendMfaResetRequest } from '../_components/sendMfaResetRequest'

export const resendMfaResetAction = async (): Promise<MfaResetRequestResult> =>
  sendMfaResetRequest()
