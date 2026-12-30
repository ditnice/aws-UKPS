'use client'

import { useRouter } from 'next/navigation'
import { useState } from 'react'

import { approveOrganisationRegistration } from '@/client/generated'
import { Button, ButtonGroup } from '@/components/Button/Button'
import { ErrorState } from '@/components/Placeholder/ErrorState'

export type ApproveOrganisationControlsProps = {
  registrationId: number
}

const ApproveOrganisationControls = ({ registrationId }: ApproveOrganisationControlsProps) => {
  const router = useRouter()
  const [hasError, setHasError] = useState(false)
  const [loading, setLoading] = useState(false)

  const approveOrganisation = async () => {
    setHasError(false)
    setLoading(true)
    try {
      const result = await approveOrganisationRegistration({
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
          An error occurred when attempting to approve the organisation.
        </ErrorState>
      )}
      <ButtonGroup>
        <Button
          data-testid="action-button"
          variant="cta"
          disabled={loading}
          onClick={approveOrganisation}
        >
          Approve organisation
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
export default ApproveOrganisationControls
