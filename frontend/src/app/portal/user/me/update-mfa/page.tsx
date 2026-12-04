import Link from 'next/link'
import { redirect } from 'next/navigation'

import { Alert } from '@/components/Alert/Alert'
import { BackLink } from '@/components/BackLink/BackLink'
import { Button, ButtonGroup } from '@/components/Button/Button'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import { ErrorState } from '@/components/Placeholder/ErrorState'

import { buildMyDetailsHref } from '../navigation'

import GenerateOtpButton from './GenerateOtpButton'
import { getOtpCookieData } from './mfaHelpers'
import { generateOtp } from './serverActions'
import SetupMfaFormWrapper from './SetupMfaFormWrapper'

type SearchParams = { error?: string; verify?: string }
type PageProps = {
  searchParams: Promise<SearchParams>
}

const errorMessages: Record<string, string> = {
  'generate-failed':
    'We could not generate a one-time passcode. Please try again, and contact support if the problem continues.',
}

const PageWrapper = ({ children }: React.PropsWithChildren) => {
  return (
    <>
      <Alert type="caution">
        <h3>If you continue, your current authentication device will be removed</h3>
        <p>
          Setting up a new authentication device will replace your current method and you cannot
          undo this. You can change your authentication device at any time in{' '}
          <Link href={buildMyDetailsHref()}>manage my details</Link>.
        </p>
      </Alert>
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
      redirect('?')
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

  return (
    <PageWrapper>
      <p>
        To update your two-factor authentication, we will first generate a one-time passcode (OTP).
        You will be asked to enter the code to confirm your identity.
      </p>
      {error && (
        <ErrorState>{errorMessages[error] ?? 'Something went wrong. Please try again.'}</ErrorState>
      )}
      <form action={generateOtp}>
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
