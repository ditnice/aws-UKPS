'use client'

import { useRouter } from 'next/navigation'
import { useState } from 'react'

import { getOrganisationsPublicOptions } from '@/client/generated'
import { Button } from '@/components/Button/Button'
import { Input } from '@/components/Input/Input'
import { errorMessages } from '@/lib/form/errorMessages'

import { saveRegistrationAnswers, useRegistrationAnswers } from '../../_lib/registrationAnswers'

import type { SubmitEvent } from 'react'

export const organisationNameQuestion = 'What is the name of your organisation?'

const fieldName = 'organisationName'

const normaliseName = (name: string) => name.trim().toLocaleLowerCase('en-GB')

// The backend rejects a duplicate name when the registration is created; this check lets the
// user know sooner. If the list cannot be fetched they carry on and the backend check applies.
async function isAlreadyRegistered(name: string): Promise<boolean> {
  try {
    const { data } = await getOrganisationsPublicOptions()
    return (data ?? []).some(
      (organisation) => normaliseName(organisation.organisationName) === normaliseName(name),
    )
  } catch {
    return false
  }
}

export function OrganisationNameForm() {
  const router = useRouter()
  const saved = useRegistrationAnswers()
  // Unset until the user types, so the saved answer shows once it has been read.
  const [enteredName, setEnteredName] = useState<string>()
  const name = enteredName ?? saved.organisationName ?? ''
  const [error, setError] = useState<string>()
  const [isSubmitting, setIsSubmitting] = useState(false)

  const handleSubmit = async (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (!name.trim()) {
      setError(errorMessages.registeringOrganisationNameRequired)
      return
    }

    setIsSubmitting(true)
    const alreadyRegistered = await isAlreadyRegistered(name)
    setIsSubmitting(false)
    if (alreadyRegistered) {
      setError(errorMessages.organisationAlreadyRegistered)
      return
    }

    saveRegistrationAnswers({ organisationName: name.trim() })
    router.push('/register-organisation/head-office-address')
  }

  return (
    <form method="post" noValidate onSubmit={handleSubmit}>
      {/* The page heading asks the question, so the label is only read by assistive technology. */}
      <label className="visually-hidden" htmlFor={fieldName}>
        {organisationNameQuestion}
      </label>
      <Input
        autoComplete="organization"
        error={Boolean(error)}
        errorMessage={error}
        label={null}
        name={fieldName}
        onChange={(event) => setEnteredName(event.target.value)}
        value={name}
        width="two-thirds"
      />

      <Button disabled={isSubmitting} type="submit" variant="cta">
        Continue
      </Button>
    </form>
  )
}
