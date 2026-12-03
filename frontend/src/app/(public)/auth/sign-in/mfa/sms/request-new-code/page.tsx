import { notFound } from 'next/navigation'

import { getSafeReturnTo } from '@/lib/auth/routing'

import { RequestNewCodeForm } from '../../_components/RequestNewCodeForm'
import { getSignInMfaChallenge } from '../../_components/signInMfaChallenge'

export default async function SignInSmsMfaRequestNewCode({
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

  return <RequestNewCodeForm username={challenge.username} returnTo={getSafeReturnTo(returnTo)} />
}
