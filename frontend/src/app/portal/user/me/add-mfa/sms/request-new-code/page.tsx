'use client'

import { RequestNewCodeForm } from '../../../_components/sms-mfa-flow/RequestNewCodeForm'
import { addSmsMfaStorage } from '../_lib/addSmsMfaStorage'

export default function RequestNewCode() {
  return (
    <RequestNewCodeForm
      storage={addSmsMfaStorage}
      paths={{
        enterPhoneNumber: '/portal/user/me/add-mfa/sms/enter-phone-number',
        checkYourPhone: '/portal/user/me/add-mfa/sms/check-your-phone',
        requestNewCode: '/portal/user/me/add-mfa/sms/request-new-code',
      }}
    />
  )
}
