'use client'

import { useRouter } from 'next/navigation'
import { useState } from 'react'

import {
  changeOrganisationRegistrationScope,
  OrganisationRegistrationType,
} from '@/client/generated'
import { Button, ButtonGroup } from '@/components/Button/Button'
import { ErrorState } from '@/components/Placeholder/ErrorState'

export type ChangeOrganisationControlsProps = {
  registrationId: number
  selectedScope: OrganisationRegistrationType
}

const ChangeOrganisationTypeControls = ({
  registrationId,
  selectedScope,
}: ChangeOrganisationControlsProps) => {
  const router = useRouter()
  const [hasError, setHasError] = useState(false)
  const [loading, setLoading] = useState(false)

  const ChangeOrganisationType = async () => {
    setHasError(false)
    setLoading(true)
    try {
      const result = await changeOrganisationRegistrationScope({
        path: { id: registrationId },
        body: {
          scope: selectedScope,
        },
      })
      if (result.error) {
        setHasError(true)
        return
      }
      router.push('/portal/organisation-registrations')
    } catch {
      setHasError(true)
    } finally {
      setLoading(false)
    }
  }
  return (
    <>
      {hasError && (
        <ErrorState data-testid="action-error">
          An error occurred when attempting to change the organisation type.
        </ErrorState>
      )}
      <ButtonGroup>
        <Button
          data-testid="action-button"
          variant="cta"
          disabled={loading}
          onClick={ChangeOrganisationType}
        >
          Confirm change
        </Button>
        <Button
          data-testid="cancel-button"
          variant="secondary"
          disabled={loading}
          onClick={() => router.push('/portal/organisation-registrations')}
        >
          Cancel
        </Button>
      </ButtonGroup>
    </>
  )
}
export default ChangeOrganisationTypeControls
