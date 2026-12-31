import Link from 'next/link'

import { Alert } from '@/components/Alert/Alert'
import { PageHeader } from '@/components/PageHeader/PageHeader'

import { getSignInPageHref } from '../../../sign-in/navigation'

const ResetMfaSuccess = () => (
  <>
    <PageHeader heading="Reset your multi-factor authentication" />
    <Alert title="Multi-factor authentication reset" type="success">
      <h3>Multi-factor authentication reset</h3>
      <p>You will need to set up multi-factor authentication again when you next sign in.</p>
    </Alert>
    <Link href={getSignInPageHref()}>Sign in to your account</Link>
  </>
)

export default ResetMfaSuccess
