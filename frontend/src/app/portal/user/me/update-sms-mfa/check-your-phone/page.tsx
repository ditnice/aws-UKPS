'use client'

import { CheckYourPhoneForm } from '../../_components/sms-mfa-flow/CheckYourPhoneForm'
import { changeSmsMfaStorage } from '../_lib/changeSmsMfaStorage'

export default function CheckYourPhone() {
  return (
    <CheckYourPhoneForm
      storage={changeSmsMfaStorage}
      paths={{
        enterPhoneNumber: '/portal/user/me/update-sms-mfa/enter-phone-number',
        checkYourPhone: '/portal/user/me/update-sms-mfa/check-your-phone',
        requestNewCode: '/portal/user/me/update-sms-mfa/request-new-code',
      }}
    />
  )
}
