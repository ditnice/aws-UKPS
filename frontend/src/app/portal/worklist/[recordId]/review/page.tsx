import { notFound } from 'next/navigation'

import { getQaReview, getUsersMe, UserRole } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { BackLink } from '@/components/BackLink/BackLink'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import { ErrorState } from '@/components/Placeholder/ErrorState'
import { Tag } from '@/components/Tag/Tag'
import { parsePositiveInteger } from '@/lib/valueParsing'

import { NotPermitted } from '../../../organisations/[id]/_components/NotPermitted'
import { qaRecordTypeLabels, qaRecordTypeTagColours } from '../../_lib/labels'

import { QaDecisionForm } from './_components/QaDecisionForm'
import { QaReviewAnswers } from './_components/QaReviewAnswers'
import { QaUpdatedSections } from './_components/QaUpdatedSections'
import { getChangedQuestionKeys } from './_lib/qaChanges'

type QaReviewPageProps = {
  params: Promise<{ recordId: string }>
}

const QaReviewPage = async ({ params }: QaReviewPageProps) => {
  const recordId = parsePositiveInteger((await params).recordId)
  if (!recordId) {
    notFound()
  }

  const client = await createServerApiClient()
  const { data: currentUser, error: currentUserError } = await getUsersMe({ client })

  if (currentUserError || !currentUser) {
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

  const { data: review, error, response } = await getQaReview({ client, path: { recordId } })

  if (response?.status === 404) {
    notFound()
  }

  const backLink = <BackLink href="/portal/worklist">Back</BackLink>

  if (response?.status === 409) {
    return (
      <section>
        <PageHeader heading="This record is not waiting for review" backLink={backLink} />
        <p>It may already have been approved or rejected.</p>
      </section>
    )
  }

  if (error || !review) {
    return (
      <section>
        <PageHeader heading="Unable to load record" backLink={backLink} />
        <ErrorState>There was a problem retrieving the record. Please try again later.</ErrorState>
      </section>
    )
  }

  const typeLabel = qaRecordTypeLabels[review.qaRecordType]

  const changedQuestionKeys = getChangedQuestionKeys(review.changes)

  return (
    <>
      <PageHeader
        heading={`Review ${typeLabel.toLowerCase()} record${review.companyCode ? `: ${review.companyCode}` : ''}`}
        backLink={backLink}
        metadata={[
          <Tag key="type" colour={qaRecordTypeTagColours[review.qaRecordType]}>
            {typeLabel}
          </Tag>,
        ]}
      />
      <QaUpdatedSections changes={review.changes} />
      {review.changes.length > 0 && <h2>Entire record</h2>}
      <QaReviewAnswers sections={review.sections} changedQuestionKeys={changedQuestionKeys} />
      <QaDecisionForm recordId={review.recordId} />
    </>
  )
}

export default QaReviewPage
