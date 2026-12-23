'use client'

import { useRouter } from 'next/navigation'
import { useMemo, useState } from 'react'

import { organisationRegistrationTypeLabels } from '@/app/portal/_lib/organisationRegistrationTypes'
import {
  changeOrganisationRegistrationScope,
  type OrganisationRegistrationType,
} from '@/client/generated'
import { Button, ButtonGroup } from '@/components/Button/Button'
import { ErrorState } from '@/components/Placeholder/ErrorState'

import { createChangeOrganisationTypeStore } from '../../../_lib/changeOrganisationTypeStore'

export type ChangeOrganisationControlsProps = {
  registrationId: number
  organisationName: string
  scopeChangeOptions: OrganisationRegistrationType[]
}

const ChangeOrganisationTypeControls = ({
  registrationId,
  organisationName,
  scopeChangeOptions,
}: ChangeOrganisationControlsProps) => {
  const router = useRouter()

  const [hasError, setHasError] = useState(false)
  const [loading, setLoading] = useState(false)

  const store = useMemo(() => createChangeOrganisationTypeStore(registrationId), [registrationId])

  const storedScope = store.useStore()

  if (storedScope.status === 'loading') {
    return <p role="status">Loading selected organisation type...</p>
  }

  if (storedScope.status === 'error' || !scopeChangeOptions.includes(storedScope.data)) {
    return (
      <>
        <ErrorState>Unable to determine the new organisation type.</ErrorState>

        <Button
          variant="secondary"
          onClick={() =>
            router.push(`/portal/organisation-registrations/${registrationId}/change-type`)
          }
        >
          Return to change organisation type
        </Button>
      </>
    )
  }

  const selectedScope = storedScope.data

  const changeOrganisationType = async () => {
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

      store.clear()

      // Redirect with the action to display the success banner.
      router.push('/portal/organisation-registrations?action=pre-registration')
    } catch {
      setHasError(true)
    } finally {
      setLoading(false)
    }
  }

  const handleCancel = () => {
    store.clear()
    router.push('/portal/organisation-registrations')
  }

  return (
    <>
      <p>
        You are about to change the organisation type of {organisationName} to{' '}
        {organisationRegistrationTypeLabels[selectedScope].toLowerCase()}.
      </p>

      <p>This will resubmit the registration request to the relevant approval body.</p>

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
          onClick={changeOrganisationType}
        >
          Confirm change
        </Button>

        <Button
          data-testid="cancel-button"
          variant="secondary"
          disabled={loading}
          onClick={handleCancel}
        >
          Cancel
        </Button>
      </ButtonGroup>
    </>
  )
}

export default ChangeOrganisationTypeControls
