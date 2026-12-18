import { notFound, redirect } from 'next/navigation'

import {
  getUsersMe,
  verifyPendingEmailAddress,
  VerifyPendingEmailAddressErrorCode,
} from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import { ErrorState } from '@/components/Placeholder/ErrorState'
import { buildSignInHref } from '@/lib/auth/routing'

const expiredLinkCodes: ReadonlySet<string> = new Set<VerifyPendingEmailAddressErrorCode>([
  'NoPendingEmail',
  'PendingEmailExpired',
  'InvalidVerificationToken',
])

type PageProps = {
  searchParams: Promise<{ verificationToken?: string }>
}

const Page = async ({ searchParams }: PageProps) => {
  const { verificationToken } = await searchParams

  if (!verificationToken) {
    notFound()
  }

  const client = await createServerApiClient()
  const { data: me } = await getUsersMe({ client })

  if (!me) {
    notFound()
  }

  const { error } = await verifyPendingEmailAddress({
    client,
    path: { userId: me.userId },
    body: { verificationToken },
  })

  if (error && 'code' in error && error.code && expiredLinkCodes.has(error.code)) {
    return (
      <>
        <PageHeader heading="This link has expired" />
        <div>
          <p>You can no longer use this link to update your email address.</p>
          <p>Sign in to UK PharmaScan to submit a new request.</p>
        </div>
      </>
    )
  }

  if (error) {
    return (
      <>
        <PageHeader heading={error.title} />
        <ErrorState>{error.detail}</ErrorState>
      </>
    )
  }

  redirect(buildSignInHref(undefined, { emailVerified: true }))
}

export default Page
