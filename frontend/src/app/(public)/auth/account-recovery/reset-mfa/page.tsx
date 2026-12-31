import { redirect } from 'next/navigation'

import { PageHeader } from '@/components/PageHeader/PageHeader'

import { createInvalidMfaResetLinkHref } from './invalid-link/navigation'
import { PageParams, parseResetMfaArgs } from './navigation'
import ResetMfaForm from './ResetMfaForm'

const ResetMfa = async (pageParams: PageParams) => {
  const { token } = await parseResetMfaArgs(pageParams)

  if (!token) {
    redirect(createInvalidMfaResetLinkHref())
  }

  return (
    <>
      <PageHeader
        preheading="Recover your UK PharmaScan account"
        heading="Reset your multi-factor authentication"
      />
      <p>Enter your password to continue.</p>
      <ResetMfaForm token={token} />
    </>
  )
}

export default ResetMfa
