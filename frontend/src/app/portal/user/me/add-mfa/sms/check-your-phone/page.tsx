'use client'

import { CheckYourPhoneForm } from '../../../_components/sms-mfa-flow/CheckYourPhoneForm'
import { addSmsMfaStorage } from '../_lib/addSmsMfaStorage'

export default function CheckYourPhone() {
  return (
    <CheckYourPhoneForm
      storage={addSmsMfaStorage}
      paths={{
        enterPhoneNumber: '/portal/user/me/add-mfa/sms/enter-phone-number',
        checkYourPhone: '/portal/user/me/add-mfa/sms/check-your-phone',
        requestNewCode: '/portal/user/me/add-mfa/sms/request-new-code',
      }}
    />
  )
}
