'use client'

import { isValidPhoneNumber } from 'libphonenumber-js/max'
import { unstable_rethrow, useRouter } from 'next/navigation'
import { useState } from 'react'

import { resendUpdateSmsMultiFactorAuthenticationCode } from '@/client/generated/sdk.gen'
import { BackLink } from '@/components/BackLink/BackLink'
import { Button } from '@/components/Button/Button'
import { Details } from '@/components/Details/Details'
import { Input } from '@/components/Input/Input'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import { ErrorState } from '@/components/Placeholder/ErrorState'
import { errorMessages } from '@/lib/form/errorMessages'

import { smsMfaFlowPaths, type SmsMfaFlow } from './flows'
import { renewSessionForAction } from './renewSessionForAction'
import { sendSmsMfaCode, type SendSmsMfaCodeResult } from './smsMfaActions'

const sendCodeErrors: Record<SendSmsMfaCodeResult['status'], { phone?: string; form?: string }> = {
  invalidPhoneNumber: { phone: errorMessages.phoneFormat },
  tooManyRequests: { form: errorMessages.tooManyMfaCodeRequests },
  codeNotSent: { form: errorMessages.mfaCodeRequestFailed },
  error: { form: errorMessages.mfaCodeRequestFailed },
}

export const RequestNewCodeForm = ({ flow }: { flow: SmsMfaFlow }) => {
  const router = useRouter()
  const { checkYourPhone, requestNewCode: returnTo } = smsMfaFlowPaths[flow]
  const [phoneNumber, setPhoneNumber] = useState('')
  const [phoneError, setPhoneError] = useState('')
  const [error, setError] = useState('')
  const [isSubmitting, setIsSubmitting] = useState(false)

  // A new number needs the step-up token, so it goes through a server action, which moves on
  // to check-your-phone itself. A blank field resends to the number already given.
  const sendToNewNumber = async (newPhoneNumber: string) => {
    if (!(await renewSessionForAction({ router, returnTo }))) {
      setError(errorMessages.mfaCodeRequestFailed)
      return
    }

    const { status } = await sendSmsMfaCode({ flow, phoneNumber: newPhoneNumber })
    const errors = sendCodeErrors[status]
    setPhoneError(errors.phone ?? '')
    setError(errors.form ?? '')
  }

  const resend = async () => {
    const result = await resendUpdateSmsMultiFactorAuthenticationCode({ credentials: 'include' })

    if (result.error) {
      setError(result.error.detail ?? errorMessages.mfaCodeRequestFailed)
      return
    }

    router.push(checkYourPhone)
  }

  const requestNewCode = async () => {
    const newPhoneNumber = phoneNumber.trim()
    setError('')
    setPhoneError('')

    if (newPhoneNumber && !isValidPhoneNumber(newPhoneNumber, 'GB')) {
      setPhoneError(errorMessages.phoneFormat)
      return
    }

    setIsSubmitting(true)

    try {
      await (newPhoneNumber ? sendToNewNumber(newPhoneNumber) : resend())
    } catch (caught) {
      unstable_rethrow(caught)
      setError(errorMessages.mfaCodeRequestFailed)
    } finally {
      setIsSubmitting(false)
    }
  }

  return (
    <>
      <PageHeader
        backLink={<BackLink href={checkYourPhone}>Back</BackLink>}
        heading="Request a new security code"
      />
      <p>
        Text messages sometimes take a few minutes to arrive. If you do not receive the text
        message, you can request a new one.
      </p>
      {error ? <ErrorState>{error}</ErrorState> : null}
      <Details summary="Change where the text message is sent">
        <Input
          name="phoneNumber"
          label="Mobile number"
          width="one-third"
          value={phoneNumber}
          onChange={(event) => setPhoneNumber(event.target.value)}
          error={Boolean(phoneError)}
          errorMessage={phoneError}
        />
      </Details>
      <Button
        variant="cta"
        buttonType="submit"
        disabled={isSubmitting}
        onClick={() => void requestNewCode()}
      >
        Request a new code
      </Button>
    </>
  )
}
