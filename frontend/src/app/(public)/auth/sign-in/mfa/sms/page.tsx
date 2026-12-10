import { notFound } from 'next/navigation'

import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import { buildSignInHref, getSafeReturnTo } from '@/lib/auth/routing'

import { getSignInMfaChallenge } from '../_components/signInMfaChallenge'
import { SignInMfaForm } from '../_components/SignInMfaForm'

export default async function SignInSmsMfa({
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

  const backLink = challenge.alternativeAvailableMethods?.includes('AuthenticatorApp') ? (
    <BackLink href={buildSignInHref(returnTo, { mfaPreference: 'AuthenticatorApp' })}>
      Use authenticator device instead
    </BackLink>
  ) : undefined

  return (
    <>
      <PageHeader heading="Check your phone" backLink={backLink} />
      <p>We have sent you a text message with a security code.</p>
      <SignInMfaForm
        method="Sms"
        username={challenge.username}
        session={challenge.session}
        alternativeAvailableMethods={challenge.alternativeAvailableMethods}
        returnTo={getSafeReturnTo(returnTo)}
      />
    </>
  )
}
