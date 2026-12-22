import { z } from 'zod'

import { addBackupSmsMfaHref } from '../../add-mfa/navigation'
import { buildUpdateUserSmsMfaLink } from '../../update-sms-mfa/navigation'

export const smsMfaFlowSchema = z.enum(['update', 'add'])

export type SmsMfaFlow = z.infer<typeof smsMfaFlowSchema>

const buildSmsMfaFlowPaths = (root: string) => ({
  root,
  enterPhoneNumber: `${root}/enter-phone-number`,
  checkYourPhone: `${root}/check-your-phone`,
  requestNewCode: `${root}/request-new-code`,
})

export const smsMfaFlowPaths: Record<SmsMfaFlow, ReturnType<typeof buildSmsMfaFlowPaths>> = {
  update: buildSmsMfaFlowPaths(buildUpdateUserSmsMfaLink()),
  add: buildSmsMfaFlowPaths(addBackupSmsMfaHref),
}

export const getChangePhoneNumberHref = (flow: SmsMfaFlow) => smsMfaFlowPaths[flow].enterPhoneNumber
