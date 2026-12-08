import Link from 'next/link'
import { redirect } from 'next/navigation'

import { BackLink } from '@/components/BackLink/BackLink'
import { Button, ButtonGroup } from '@/components/Button/Button'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import { ErrorState } from '@/components/Placeholder/ErrorState'

import { NewAuthenticationAlert } from '../_components/NewAuthenticationAlert'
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
    'Sorry, there was a problem. Try again. If it keeps happening, contact support.',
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
        You&apos;ll need your phone or another device with an authenticator app, such as Google
        Authenticator or Microsoft Authenticator.
      </p>
      <p>
        On the next screen, you&apos;ll scan a QR code with the app and then enter the 6-digit code
        it shows.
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
