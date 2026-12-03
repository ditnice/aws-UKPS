import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'

import { ChangePasswordForm } from './_components/ChangePasswordForm'

export default async function ChangePassword() {
  return (
    <>
      <PageHeader
        backLink={<BackLink href="manage-details">Back</BackLink>}
        heading="Change your password"
      ></PageHeader>
      <p>
        When you change your password, you will be signed out. You will need to sign in again using
        your new password.
      </p>
      <ChangePasswordForm />
    </>
  )
}
