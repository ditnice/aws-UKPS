import { z } from 'zod'

import { getConfirmIdentityPageHref } from '@/app/portal/confirm-identity/navigation'

import { addBackupSmsMfaHref } from '../../add-mfa/navigate'
import { buildUpdateUserSmsMfaLink } from '../../update-sms-mfa/navigate'

export const smsMfaFlowSchema = z.enum(['update', 'add'])

export type SmsMfaFlow = z.infer<typeof smsMfaFlowSchema>

type SmsMfaFlowPaths = {
  enterPhoneNumber: string
  checkYourPhone: string
  requestNewCode: string
}

export const smsMfaFlowPaths: Record<SmsMfaFlow, SmsMfaFlowPaths> = {
  update: {
    enterPhoneNumber: buildUpdateUserSmsMfaLink(),
    checkYourPhone: '/portal/user/me/update-sms-mfa/check-your-phone',
    requestNewCode: '/portal/user/me/update-sms-mfa/request-new-code',
  },
  add: {
    enterPhoneNumber: addBackupSmsMfaHref,
    checkYourPhone: '/portal/user/me/add-mfa/sms/check-your-phone',
    requestNewCode: '/portal/user/me/add-mfa/sms/request-new-code',
  },
}

// Sending a code uses up the step-up token, so going back to the number needs a new one.
export const getChangePhoneNumberHref = (flow: SmsMfaFlow) =>
  getConfirmIdentityPageHref({ returnTo: smsMfaFlowPaths[flow].enterPhoneNumber })
