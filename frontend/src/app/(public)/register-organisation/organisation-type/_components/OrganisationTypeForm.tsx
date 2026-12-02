'use client'

import { useRouter } from 'next/navigation'
import { useState } from 'react'

import { Button } from '@/components/Button/Button'
import { Radio, Radios } from '@/components/Radios/Radios'

import {
  organisationTypes,
  saveRegistrationAnswers,
  useRegistrationAnswers,
  type OrganisationTypeValue,
} from '../../_lib/registrationAnswers'

import styles from './OrganisationTypeForm.module.scss'

import type { SubmitEvent } from 'react'

export const organisationTypeQuestion = 'What type of organisation are you registering?'

export function OrganisationTypeForm({ continueHref }: { continueHref: string }) {
  const router = useRouter()
  const saved = useRegistrationAnswers()
  // Unset until the user picks an option, so the saved answer shows once it has been read.
  const [chosenType, setChosenType] = useState<OrganisationTypeValue>()
  const selectedType = chosenType ?? saved?.organisationType
  const [radioError, setRadioError] = useState(false)

  const handleSubmit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (!selectedType) {
      setRadioError(true)
      return
    }

    saveRegistrationAnswers({ organisationType: selectedType })
    router.push(continueHref)
  }

  return (
    <form method="post" noValidate onSubmit={handleSubmit}>
      {/* The page heading asks the question, so the legend is only read by assistive technology. */}
      <Radios
        className={styles.legendAsHeading}
        error={radioError ? 'Select an option' : undefined}
        hint="Select the option that best describes your organisation."
        legend={organisationTypeQuestion}
        name="organisationType"
        onChange={(value) => {
          const type = organisationTypes.find((type) => type.value === value)
          if (type) {
            setChosenType(type.value)
            setRadioError(false)
          }
        }}
        value={selectedType ?? null}
      >
        {organisationTypes.map((type) => (
          <Radio key={type.value} label={type.label} value={type.value} />
        ))}
      </Radios>

      <Button type="submit" variant="cta">
        Continue
      </Button>
    </form>
  )
}
