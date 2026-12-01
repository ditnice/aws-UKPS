'use client'

import { useRouter } from 'next/navigation'
import { useState } from 'react'

import { Button } from '@/components/Button/Button'
import { Textarea } from '@/components/Textarea/Textarea'
import { errorMessages } from '@/lib/form/errorMessages'

import { saveRegistrationAnswers, useRegistrationAnswers } from '../../_lib/registrationAnswers'

import type { ChangeEvent, SubmitEvent } from 'react'

export function HeadOfficeAddressForm() {
  const router = useRouter()
  const saved = useRegistrationAnswers()
  // Unset until the user types, so the saved answer shows once it has been read.
  const [enteredAddress, setEnteredAddress] = useState<string>()
  const address = enteredAddress ?? saved.headOfficeAddress ?? ''
  const [error, setError] = useState(false)

  const handleSubmit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (!address.trim()) {
      setError(true)
      return
    }

    saveRegistrationAnswers({ headOfficeAddress: address.trim() })
    router.push('/register-organisation/head-office-contact-details')
  }

  return (
    <form method="post" noValidate onSubmit={handleSubmit}>
      <Textarea
        autoComplete="street-address"
        error={error}
        errorMessage={errorMessages.headOfficeAddressRequired}
        label="Head office address"
        name="headOfficeAddress"
        onChange={(event: ChangeEvent<HTMLTextAreaElement>) =>
          setEnteredAddress(event.target.value)
        }
        value={address}
      />

      <Button type="submit" variant="cta">
        Continue
      </Button>
    </form>
  )
}
