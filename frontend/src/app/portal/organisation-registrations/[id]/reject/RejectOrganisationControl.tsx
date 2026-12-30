'use client'

import { useRouter } from 'next/navigation'
import { useState } from 'react'

import { rejectOrganisationRegistration } from '@/client/generated'
import { Button, ButtonGroup } from '@/components/Button/Button'
import { ErrorState } from '@/components/Placeholder/ErrorState'

export type RejectOrganisationControlsProps = {
  registrationId: number
}

const RejectOrganisationControls = ({ registrationId }: RejectOrganisationControlsProps) => {
  const router = useRouter()
  const [hasError, setHasError] = useState(false)
  const [loading, setLoading] = useState(false)

  const rejectOrganisation = async () => {
    setHasError(false)
    setLoading(true)
    try {
      const result = await rejectOrganisationRegistration({
        path: { id: registrationId },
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
          An error occurred when attempting to reject the organisation.
        </ErrorState>
      )}
      <ButtonGroup>
        <Button
          data-testid="action-button"
          variant="cta"
          disabled={loading}
          onClick={rejectOrganisation}
        >
          Reject organisation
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
export default RejectOrganisationControls
