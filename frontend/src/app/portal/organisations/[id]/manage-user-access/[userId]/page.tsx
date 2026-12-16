import { notFound } from 'next/navigation'

import { getUserDetailsWithinOrganisation, getUsersMe } from '@/client/generated/sdk.gen'
import { createServerApiClient } from '@/client/server-api'
import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'

import ManageUserAccessActions from './_components/ManageUserAccessActions'

interface Props {
  params: Promise<{ id: string; userId: string }>
}

export default async function ManageUserAccess({ params }: Props) {
  const { id, userId } = await params
  const organisationId = Number(id)
  const selectedUserId = Number(userId)

  if (!Number.isInteger(organisationId) || !Number.isInteger(selectedUserId)) {
    notFound()
  }

  const apiClient = await createServerApiClient()

  const { data: user, response } = await getUserDetailsWithinOrganisation({
    client: apiClient,
    path: { userId: selectedUserId, organisationId },
  })

  const { data: currentUser, error: currentUserError } = await getUsersMe({
    client: apiClient,
  })

  if (currentUserError || !currentUser) {
    return (
      <section>
        <PageHeader heading="Unable to load current user" />
        <p role="alert">There was a problem retrieving the current user. Please try again later.</p>
      </section>
    )
  }

  if (response?.status === 404 || user?.status === 'Removed') {
    notFound()
  }
  const backLink = <BackLink href={`/portal/organisations/${organisationId}`}>Back</BackLink>

  if (!user) {
    return (
      <>
        <PageHeader backLink={backLink} heading="Manage users in your organisation" />
        <p role="alert">There was a problem retrieving the user. Please try again later.</p>
      </>
    )
  }

  return (
    <>
      <PageHeader backLink={backLink} heading="Manage users in your organisation" />
      <p>
        {user.workEmail} is a {user.userRole.toLowerCase()} user.
      </p>
      {user.userId === currentUser.userId ? (
        <p>You cannot manage your own access from this page.</p>
      ) : (
        <ManageUserAccessActions user={user} />
      )}
    </>
  )
}
