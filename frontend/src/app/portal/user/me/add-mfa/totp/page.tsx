import { redirect } from 'next/navigation'

import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import { ErrorState } from '@/components/Placeholder/ErrorState'
import { requireStepUp } from '@/lib/auth/step-up/stepUpToken'

import { buildMyDetailsHref } from '../../navigation'
import GenerateOtpButton from '../../update-mfa/GenerateOtpButton'
import { getOtpCookieData } from '../../update-mfa/mfaHelpers'
import { generateOtp } from '../../update-mfa/serverActions'
import SetupMfaFormWrapper from '../../update-mfa/SetupMfaFormWrapper'
import { addBackupTotpMfaHref } from '../navigate'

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
      <PageHeader
        backLink={<BackLink href={buildMyDetailsHref()} />}
        heading="Add an authentication device"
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
      redirect(addBackupTotpMfaHref)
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

  // Not needed above: generating the code has already used the token.
  await requireStepUp({ returnTo: addBackupTotpMfaHref })

  return (
    <PageWrapper>
      <p>
        Your authentication device will be your main way to sign in.
        <br />
        We will give you a one-time code. Enter it on the next step to confirm it&apos;s you.
        <br />
        If you cannot use your authentication device, you can use a code we send by text message.
      </p>
      {error && (
        <ErrorState>{errorMessages[error] ?? 'Something went wrong. Please try again.'}</ErrorState>
      )}
      <form action={generateOtp.bind(null, 'add')}>
        <GenerateOtpButton />
      </form>
    </PageWrapper>
  )
}

export default Page
