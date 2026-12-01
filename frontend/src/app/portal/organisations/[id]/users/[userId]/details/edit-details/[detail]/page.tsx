import { ReactNode } from 'react'

import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import { ErrorState } from '@/components/Placeholder/ErrorState'
import { errorMessages } from '@/lib/form/errorMessages'

import { getUser } from '../../dataRetrieval'

import EditUserDetailForm from './editUserDetailValue/EditUserDetailForm'
import EditUserEmailForm from './editUserEmail/EditUserEmailForm'
import {
  buildReturnLink,
  buildSuccessRedirect,
  findTypedPageProps,
  PageProps,
  UserDetail,
} from './navigation'
import PendingEmailUpdateAlert from './PendingEmailUpdateAlert'

const PageWrapper = (
  props: React.PropsWithChildren & { label: string; returnLink?: string; header?: ReactNode },
) => {
  return (
    <>
      {props.header}
      <PageHeader
        backLink={props.returnLink ? <BackLink href={props.returnLink} /> : undefined}
        heading={`Edit ${props.label.toLocaleLowerCase()}`}
      />
      {props.children}
    </>
  )
}

const userDetailLabels: Record<UserDetail, string> = {
  fullName: 'Full name',
  contactNumber: 'Contact number',
  email: 'Work email address',
}

const Page = async (props: PageProps) => {
  const params = await findTypedPageProps(props)
  const { detail, userId, organisationId } = params

  const { user, error, viewingCurrentUser } = await getUser(organisationId, userId)
  const label = userDetailLabels[detail]

  if (!user || error) {
    // If the current user couldn't be loaded we don't know whether these are their own details,
    // so there is no reliable page to go back to.
    const errorReturnLink =
      viewingCurrentUser === undefined
        ? undefined
        : buildReturnLink({ organisationId, userId, viewingCurrentUser })

    return (
      <PageWrapper label={label} returnLink={errorReturnLink}>
        <ErrorState>
          {viewingCurrentUser === false
            ? errorMessages.failedToRetrieveUser
            : errorMessages.failedToRetrieveCurrentUser}
        </ErrorState>
      </PageWrapper>
    )
  }

  const returnLink = buildReturnLink({ organisationId, userId, viewingCurrentUser })
  const onSuccessRedirect = buildSuccessRedirect({
    organisationId,
    userId,
    detail,
    viewingCurrentUser,
  })

  const getHeader = () => {
    if (params.detail === 'email' && user.pendingWorkEmail) {
      return (
        <>
          <PendingEmailUpdateAlert
            {...params}
            {...user.pendingWorkEmail}
            returnLink={returnLink}
            viewingCurrentUser={viewingCurrentUser}
          />
        </>
      )
    }
    return undefined
  }

  const getForm = () => {
    switch (detail) {
      case 'fullName':
        return (
          <EditUserDetailForm
            label={label}
            userId={user.userId}
            property="FullName"
            initialValue={user.fullName}
            onSuccessRedirect={onSuccessRedirect}
          />
        )
      case 'email':
        return (
          <EditUserEmailForm
            userId={user.userId}
            initialValue={user.workEmail}
            onSuccessRedirect={onSuccessRedirect}
          />
        )
      case 'contactNumber':
        return (
          <EditUserDetailForm
            label={label}
            userId={user.userId}
            property="WorkPhone"
            initialValue={user.workTelephone}
            onSuccessRedirect={onSuccessRedirect}
          />
        )
    }
  }

  return (
    <>
      <PageWrapper label={label} header={getHeader()} returnLink={returnLink}>
        {getForm()}
      </PageWrapper>
    </>
  )
}

export default Page
