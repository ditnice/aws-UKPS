import Link from 'next/link'
import { redirect } from 'next/navigation'

import { BackLink } from '@/components/BackLink/BackLink'
import { Button, ButtonGroup } from '@/components/Button/Button'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import { ErrorState } from '@/components/Placeholder/ErrorState'
import { requireStepUp } from '@/lib/auth/step-up/stepUpToken'

import { NewAuthenticationAlert } from '../_components/NewAuthenticationAlert'
import { buildMyDetailsHref } from '../navigation'

import GenerateOtpButton from './GenerateOtpButton'
import { getOtpCookieData } from './mfaHelpers'
import { buildUpdateUserMfaLink } from './navigate'
import { generateOtp } from './serverActions'
import SetupMfaFormWrapper from './SetupMfaFormWrapper'

type SearchParams = { error?: string; verify?: string }
type PageProps = {
  searchParams: Promise<SearchParams>
}

const errorMessages: Record<string, string> = {
  'unknown-outcome':
    'Something went wrong and we could not confirm whether a one-time passcode was generated. Please try again.',
}

const PageWrapper = ({ children }: React.PropsWithChildren) => {
  return (
    <>
      <NewAuthenticationAlert />
      <PageHeader
        backLink={<BackLink href={buildMyDetailsHref()} />}
        heading="Reset your authenticator"
      />
      {children}
    </>
  )
}

const Page = async ({ searchParams }: PageProps) => {
  const { error, verify } = await searchParams

  if (verify) {
    const setup = await getOtpCookieData()
    // No challenge (expired after 10 mins, or the user landed here directly)
    if (!setup) {
      redirect(buildUpdateUserMfaLink())
    }
    return (
      <PageWrapper>
        <SetupMfaFormWrapper
          redirectOnSuccess={buildMyDetailsHref({ mfaUpdated: 'primary' })}
          setup={setup}
        />
      </PageWrapper>
    )
  }

  // Not needed above: generating the code has already used the token.
  await requireStepUp({ returnTo: buildUpdateUserMfaLink() })

  return (
    <PageWrapper>
      <p>
        To update your two-factor authentication, we will first generate a one-time passcode (OTP).
        You will be asked to enter the code to confirm your identity.
      </p>
      {error && (
        <ErrorState>{errorMessages[error] ?? 'Something went wrong. Please try again.'}</ErrorState>
      )}
      <form action={generateOtp.bind(null, 'update')}>
        <ButtonGroup>
          <GenerateOtpButton />
          <Button elementType={Link} href={buildMyDetailsHref()} variant="secondary">
            Cancel
          </Button>
        </ButtonGroup>
      </form>
    </PageWrapper>
  )
}

export default Page
