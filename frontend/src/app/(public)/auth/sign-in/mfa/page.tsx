import { notFound } from 'next/navigation'

import { PageHeader } from '@/components/PageHeader/PageHeader'
import { getSafeReturnTo } from '@/lib/auth/routing'

import { getSignInMfaChallenge } from './_components/signInMfaChallenge'
import { SignInMfaForm } from './_components/SignInMfaForm'

export default async function SignInMfa({
  searchParams,
}: {
  searchParams: Promise<{ returnTo?: string }>
}) {
  const { returnTo } = await searchParams
  const challenge = await getSignInMfaChallenge()

  if (!challenge) {
    // The challenge cookie should be set by the sign-in page.
    notFound()
  }

  return (
    <>
      <PageHeader heading="Enter the code from your chosen authenticator" />
      <SignInMfaForm
        username={challenge.username}
        session={challenge.session}
        returnTo={getSafeReturnTo(returnTo)}
      />
    </>
  )
}
