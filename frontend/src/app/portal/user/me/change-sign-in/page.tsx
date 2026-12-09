import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'

import { buildMyDetailsHref } from '../navigation'

import { ChangePasswordForm } from './_components/ChangePasswordForm'

export const dynamic = 'force-dynamic'

export default async function ChangePassword() {
  return (
    <>
      <div>Test Content</div>
      <PageHeader
        backLink={<BackLink href={buildMyDetailsHref()}>Back</BackLink>}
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
