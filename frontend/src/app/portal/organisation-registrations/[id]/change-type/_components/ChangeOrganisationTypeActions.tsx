'use client'

import { useRouter } from 'next/navigation'
import { useState } from 'react'

import type { OrganisationRegistrationType } from '@/client/generated/types.gen'
import { Button } from '@/components/Button/Button'
import { Radio, Radios } from '@/components/Radios/Radios'

import type { SubmitEvent } from 'react'

interface Props {
  registrationId: number
  scopeChangeOptions: OrganisationRegistrationType[]
}

const organisationTypeLabels: Record<OrganisationRegistrationType, string> = {
  TreatmentMedicines: 'Treatment medicines organisation',
  PreventativeVaccines: 'Preventative vaccines organisation',
  TreatmentMedicinesAndPreventativeVaccines:
    'Treatment medicines and preventative vaccines organisation',
  HorizonScanning: 'Horizon scanning organisation',
  StrategicReporting: 'Strategic reporting organisation',
}

export default function ChangeOrganisationTypeActions({
  registrationId,
  scopeChangeOptions,
}: Props) {
  const router = useRouter()

  const [radioError, setRadioError] = useState(false)
  const [selectedScope, setSelectedScope] = useState<OrganisationRegistrationType>()

  const baseRoute = `/portal/organisation-registrations/${registrationId}`

  if (!scopeChangeOptions.length) {
    return <p>No organisation type changes are available for this registration.</p>
  }

  const handleSubmit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()

    if (!selectedScope || !scopeChangeOptions.includes(selectedScope)) {
      setRadioError(true)
      return
    }

    router.push(`${baseRoute}/change-type/confirmation?scope=${encodeURIComponent(selectedScope)}`)
  }

  return (
    <form onSubmit={handleSubmit}>
      <Radios
        aria-label="Select an organisation type"
        name="scope"
        error={radioError ? 'Select an option' : undefined}
        value={selectedScope ?? null}
        onChange={(value) => {
          const option = scopeChangeOptions.find((scope) => scope === value)

          if (option) {
            setSelectedScope(option)
            setRadioError(false)
          }
        }}
      >
        {scopeChangeOptions.map((scope) => (
          <Radio key={scope} label={organisationTypeLabels[scope]} value={scope} />
        ))}
      </Radios>

      <Button type="submit" variant="cta">
        Continue
      </Button>
    </form>
  )
}
