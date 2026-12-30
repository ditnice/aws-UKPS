'use client'

import { useRouter } from 'next/navigation'
import { useMemo, useState } from 'react'

import type { OrganisationRegistrationType } from '@/client/generated/types.gen'
import { Button } from '@/components/Button/Button'
import { ErrorState } from '@/components/Placeholder/ErrorState'
import { Radio, Radios } from '@/components/Radios/Radios'

import { createChangeOrganisationTypeStore } from '../../../_lib/changeOrganisationTypeStore'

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
  const [storageError, setStorageError] = useState(false)
  const [selectedScope, setSelectedScope] = useState<OrganisationRegistrationType>()

  const store = useMemo(() => createChangeOrganisationTypeStore(registrationId), [registrationId])

  const baseRoute = `/portal/organisation-registrations/${registrationId}`

  if (!scopeChangeOptions.length) {
    return <p>No organisation type changes are available for this registration.</p>
  }

  const handleSubmit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()

    setStorageError(false)

    if (!selectedScope || !scopeChangeOptions.includes(selectedScope)) {
      setRadioError(true)
      return
    }

    if (!store.set(selectedScope)) {
      setStorageError(true)
      return
    }

    router.push(`${baseRoute}/change-type/confirmation`)
  }

  return (
    <form onSubmit={handleSubmit}>
      {storageError && (
        <ErrorState>Unable to save the selected organisation type. Please try again.</ErrorState>
      )}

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
