import { notFound } from 'next/navigation'

import { getUserDetailsWithinOrganisation } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { BackLink } from '@/components/BackLink/BackLink'
import { Button, ButtonGroup } from '@/components/Button/Button'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import { ErrorState } from '@/components/Placeholder/ErrorState'

import { parseTypedProps } from './navigations'

type ConfirmResetUsersMfaPageProps = {
  params: Promise<{ id: string; userId: string }>
}

const ConfirmResetUsersMfaPage = async ({ params }: ConfirmResetUsersMfaPageProps) => {
  const { organisationId, userId } = parseTypedProps(await params)

  return (
    <>
      <PageHeader
        heading="Reset multi-factor authentication"
        backLink={
          <BackLink
            href={`/portal/organisations/${organisationId}/manage-user-access/${userId}/details`}
          >
            Back
          </BackLink>
        }
      />
      <PageContent organisationId={organisationId} userId={userId} />
    </>
  )
}

const PageContent = async ({
  organisationId,
  userId,
}: {
  organisationId: number
  userId: number
}) => {
  const apiClient = await createServerApiClient()
  const {
    data: user,
    error,
    response,
  } = await getUserDetailsWithinOrganisation({
    path: { organisationId, userId },
    client: apiClient,
  })

  if (response?.status === 404) notFound()

  if (!user || error) {
    return <ErrorState>An error occurred when trying to retrieve the user.</ErrorState>
  }

  return (
    <>
      <p>
        You are about to reset multi-factor authentication for <strong>{user.workEmail}</strong>.
      </p>
      <p>They will need to set up a new authenticator when they next sign in.</p>
      <ButtonGroup>
        <Button variant="cta">Reset MFA</Button>
        <Button variant="secondary">Cancel</Button>
      </ButtonGroup>
    </>
  )
}

export default ConfirmResetUsersMfaPage
