import { notFound } from 'next/navigation'

import { getUsersMe, UserRole } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import { parsePositiveInteger } from '@/lib/valueParsing'

import { NotPermitted } from '../../../../../organisations/[id]/_components/NotPermitted'
import { ConfirmQaDecisionControls } from '../../_components/ConfirmQaDecisionControls'
import { buildQaReviewHref, qaDecisionOrder, qaDecisions } from '../../_lib/qaDecisions'

type QaConfirmPageProps = {
  params: Promise<{ recordId: string; decision: string }>
}

const QaConfirmPage = async ({ params }: QaConfirmPageProps) => {
  const { recordId: recordIdParam, decision: decisionPath } = await params
  const recordId = parsePositiveInteger(recordIdParam)
  const decision = qaDecisionOrder.find((candidate) => qaDecisions[candidate].path === decisionPath)
  if (!recordId || !decision) {
    notFound()
  }

  const { data: currentUser, error } = await getUsersMe({ client: await createServerApiClient() })

  if (error || !currentUser) {
    return (
      <section>
        <PageHeader heading="Unable to load current user" />
        <p role="alert">There was a problem retrieving the current user. Please try again later.</p>
      </section>
    )
  }

  if (currentUser.userRole !== UserRole.SUPER) {
    return <NotPermitted contactChampion={false} />
  }

  const { confirmHeading, confirmIntro } = qaDecisions[decision]

  return (
    <>
      <PageHeader
        backLink={<BackLink href={buildQaReviewHref(recordId)}>Back</BackLink>}
        heading={confirmHeading}
      />
      {confirmIntro && <p>{confirmIntro}</p>}
      <ConfirmQaDecisionControls recordId={recordId} decision={decision} />
    </>
  )
}

export default QaConfirmPage
