import { notFound } from 'next/navigation'

import { PageHeader } from '@/components/PageHeader/PageHeader'
import { getSafeReturnTo } from '@/lib/auth/routing'

import { getSignInMfaChallenge } from './_components/signInMfaChallenge'
import { SignInMfaForm } from './_components/SignInMfaForm'
import { PageParams, parseTypedPageParams } from './navigation'

export default async function SignInMfa(pageParams: PageParams) {
  const { returnTo } = await parseTypedPageParams(pageParams)
  const challenge = await getSignInMfaChallenge()

  if (!challenge) {
    // The challenge cookie should be set by the sign-in page.
    notFound()
  }

  return (
    <>
      <PageHeader heading="Enter the code from your chosen authenticator" />
      <SignInMfaForm
        method="AuthenticatorApp"
        username={challenge.username}
        session={challenge.session}
        returnTo={getSafeReturnTo(returnTo)}
        alternativeAvailableMethods={challenge.alternativeAvailableMethods}
        canResetMfa={challenge.canResetMfa}
      />
    </>
  )
}
