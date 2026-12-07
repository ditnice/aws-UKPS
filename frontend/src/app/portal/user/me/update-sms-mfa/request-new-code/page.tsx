'use client'

import { RequestNewCodeForm } from '../../_components/sms-mfa-flow/RequestNewCodeForm'
import { changeSmsMfaStorage } from '../_lib/changeSmsMfaStorage'

export default function RequestNewCode() {
  return (
    <RequestNewCodeForm
      storage={changeSmsMfaStorage}
      paths={{
        enterPhoneNumber: '/portal/user/me/update-sms-mfa/enter-phone-number',
        checkYourPhone: '/portal/user/me/update-sms-mfa/check-your-phone',
        requestNewCode: '/portal/user/me/update-sms-mfa/request-new-code',
      }}
    />
  )
}
