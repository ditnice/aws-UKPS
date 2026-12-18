'use client'

import { isValidPhoneNumber } from 'libphonenumber-js/max'
import { useRouter } from 'next/navigation'
import { useState } from 'react'

import {
  initiateUpdateSmsMultiFactorAuthentication,
  resendUpdateSmsMultiFactorAuthenticationCode,
} from '@/client/generated/sdk.gen'
import { BackLink } from '@/components/BackLink/BackLink'
import { Button } from '@/components/Button/Button'
import { Details } from '@/components/Details/Details'
import { Input } from '@/components/Input/Input'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import { ErrorState } from '@/components/Placeholder/ErrorState'
import { errorMessages } from '@/lib/form/errorMessages'

import { smsMfaFlowPaths, type SmsMfaFlow } from './flows'

// Blank field resends to the number already given; a new number restarts the update.
const sendCode = (phoneNumber: string) =>
  phoneNumber
    ? initiateUpdateSmsMultiFactorAuthentication({ body: { phoneNumber }, credentials: 'include' })
    : resendUpdateSmsMultiFactorAuthenticationCode({ credentials: 'include' })

export const RequestNewCodeForm = ({ flow }: { flow: SmsMfaFlow }) => {
  const router = useRouter()
  const { checkYourPhone } = smsMfaFlowPaths[flow]
  const [phoneNumber, setPhoneNumber] = useState('')
  const [phoneError, setPhoneError] = useState('')
  const [error, setError] = useState('')
  const [isSubmitting, setIsSubmitting] = useState(false)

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
      const result = await sendCode(newPhoneNumber)

      if (result.error) {
        if (newPhoneNumber && result.response?.status === 400) {
          setPhoneError(errorMessages.phoneFormat)
          return
        }

        setError(result.error.detail ?? errorMessages.mfaCodeRequestFailed)
        return
      }

      router.push(checkYourPhone)
    } catch {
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
