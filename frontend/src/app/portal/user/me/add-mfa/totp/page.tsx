import { redirect } from 'next/navigation'

import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import { ErrorState } from '@/components/Placeholder/ErrorState'

import { buildMyDetailsHref } from '../../navigation'
import GenerateOtpButton from '../../update-mfa/GenerateOtpButton'
import { getOtpCookieData } from '../../update-mfa/mfaHelpers'
import { generateOtp } from '../../update-mfa/serverActions'
import SetupMfaFormWrapper from '../../update-mfa/SetupMfaFormWrapper'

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
      <PageHeader
        backLink={<BackLink href={buildMyDetailsHref()} />}
        heading="Add an authenticator app"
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
          redirectOnSuccess={buildMyDetailsHref({ mfaUpdated: 'secondary' })}
          setup={setup}
        />
      </PageWrapper>
    )
  }

  return (
    <PageWrapper>
      <p>Your authenticator app will be your main way to sign in.</p>
      <p>
        We will give you a security code in your authenticator app. Enter it on the next step to
        confirm it&apos;s you. A security code helps confirm it&apos;s you when you sign in.
      </p>
      <p>
        If you cannot use your authenticator app, you can use a security code that we send by text
        message.
      </p>
      {error && (
        <ErrorState>{errorMessages[error] ?? 'Something went wrong. Please try again.'}</ErrorState>
      )}
      <form action={generateOtp}>
        <GenerateOtpButton />
      </form>
    </PageWrapper>
  )
}

export default Page
