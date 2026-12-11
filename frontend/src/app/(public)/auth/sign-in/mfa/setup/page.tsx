'use client'

import Link from 'next/link'
import { useState } from 'react'

import { buildPortalRecordActionHref } from '@/app/portal/organisations/[id]/records/_lib/recordActionAlert'
import { MfaMethod } from '@/client/generated'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import SetupMfaForm from '@/lib/auth/mfa/SetupMfaForm'
import { navigateOnSuccessfulAuth } from '@/lib/auth/navigateOnSuccessfulAuth'
import { getSafeReturnTo, signInPath } from '@/lib/auth/routing'

import { useSignInMfaSetupStore } from './_lib/signInMfaSetupStorage'
import { buildSignInMfaSetupSmsEnterPhoneNumberHref } from './sms/enter-phone-number/navigation'

export default function SignInMfaSetup() {
  const setupState = useSignInMfaSetupStore()
  const [success, setSuccess] = useState(false)

  if (setupState.status === 'loading' || success) return null

  if (setupState.status === 'error') {
    return (
      <>
        <PageHeader heading="There is a problem setting up two-factor authentication"></PageHeader>
        <p>
          We could not find your two-factor authentication setup details.{' '}
          <Link href={signInPath}>Sign in again</Link> to continue.
        </p>
      </>
    )
  }

  const { data: setup, clear: clearSetup } = setupState

  return (
    <>
      <PageHeader heading="Set up two-factor authentication"></PageHeader>
      <p>
        You need to set up two-factor authentication before you can sign in. We use it to help
        protect your account. Scan the QR code using your chosen authenticator.
      </p>
      <SetupMfaForm
        setup={{
          type: 'signIn',
          username: setup.username,
          authenticationSession: setup.authenticationSession,
          otpAuthUri: setup.otpAuthUri,
          returnTo: setup.returnTo,
        }}
        alternativeHref={buildSignInMfaSetupSmsEnterPhoneNumberHref()}
        onSuccess={() => {
          setSuccess(true)
          clearSetup()
          // Through the portal root, which knows the organisation, to show the success banner
          void navigateOnSuccessfulAuth({
            returnTo:
              getSafeReturnTo(setup.returnTo) ?? buildPortalRecordActionHref('mfa-setup-complete'),
            mfaMethodUsed: MfaMethod.AUTHENTICATOR_APP,
          })
        }}
      />
    </>
  )
}
