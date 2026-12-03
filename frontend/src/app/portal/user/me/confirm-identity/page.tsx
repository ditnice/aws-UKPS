import Link from 'next/link'
import { redirect } from 'next/navigation'

import { UkpsChallengeType } from '@/client/generated'
import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'

import { buildMyDetailsHref } from '../navigation'

import { getStepUpChallenge } from './challenge'
import CodeForm from './CodeForm'
import {
  buildConfirmIdentityHref,
  parseTypedParamsFromSearchParams,
  type SearchParams,
} from './navigation'
import PasswordForm from './PasswordForm'

type PageProps = {
  searchParams: Promise<SearchParams>
}

const PageWrapper = ({ children }: React.PropsWithChildren) => (
  <>
    <PageHeader backLink={<BackLink href={buildMyDetailsHref()} />} heading="Confirm it’s you" />
    {children}
  </>
)

const Page = async ({ searchParams }: PageProps) => {
  const { returnTo, step } = parseTypedParamsFromSearchParams(await searchParams)

  if (step === 'code') {
    const challenge = await getStepUpChallenge()
    if (!challenge) {
      redirect(buildConfirmIdentityHref({ returnTo }))
    }

    const isSms =
      challenge.challengeType === UkpsChallengeType.SMS_MULTI_FACTOR_AUTHENTICATION_REQUIRED

    return (
      <PageWrapper>
        <p>
          {isSms
            ? 'We have sent a text message with a security code to your phone.'
            : 'Enter the 6-digit code shown in your authenticator app.'}
        </p>
        <CodeForm label={isSms ? 'Security code' : 'Authentication code'} returnTo={returnTo} />
        <p>
          <Link href={buildConfirmIdentityHref({ returnTo })}>
            {isSms ? 'Not received a text message? Start again' : 'Start again'}
          </Link>
        </p>
      </PageWrapper>
    )
  }

  return (
    <PageWrapper>
      <p>To make this change, confirm it’s you by entering your password.</p>
      <PasswordForm returnTo={returnTo} />
    </PageWrapper>
  )
}

export default Page
