import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import { requireStepUp } from '@/lib/auth/step-up/stepUpToken'

import { buildMyDetailsHref } from '../navigation'

import { ChangePasswordForm } from './_components/ChangePasswordForm'
import { buildChangePasswordHref } from './navigations'

export const dynamic = 'force-dynamic'

const ChangePassword = async () => {
  const returnTo = buildChangePasswordHref()
  await requireStepUp({ returnTo })

  return (
    <>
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

export default ChangePassword
