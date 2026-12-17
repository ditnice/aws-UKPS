import { z } from 'zod'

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

export const getChangePhoneNumberHref = (flow: SmsMfaFlow) => smsMfaFlowPaths[flow].enterPhoneNumber
