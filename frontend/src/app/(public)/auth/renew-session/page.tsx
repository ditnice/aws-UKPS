import { PageHeader } from '@/components/PageHeader/PageHeader'
import { getRenewSessionReturnTo } from '@/lib/auth/renewSessionRouting'

import { RenewSession } from './_components/RenewSession'

type RenewSessionPageProps = {
  searchParams: Promise<{
    returnTo?: string
    attempted?: string
  }>
}

// Loading this page changes nothing on the server. Renewal happens in the browser, because only
// a request to /backend-api/auth carries the refresh cookie.
export default async function RenewSessionPage({ searchParams }: RenewSessionPageProps) {
  const { returnTo, attempted } = await searchParams

  return (
    <>
      <PageHeader heading="Renewing your session" />
      <RenewSession returnTo={getRenewSessionReturnTo(returnTo)} attempted={attempted === '1'} />
    </>
  )
}
