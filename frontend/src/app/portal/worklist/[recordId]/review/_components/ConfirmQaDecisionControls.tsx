'use client'

import Link from 'next/link'
import { useRouter } from 'next/navigation'
import { useEffect, useState } from 'react'

import { decideQaReview } from '@/client/generated'
import type { QaDecision } from '@/client/generated'
import { Button, ButtonGroup } from '@/components/Button/Button'
import { ErrorState } from '@/components/Placeholder/ErrorState'
import { SummaryList, SummaryListRow } from '@/components/SummaryList/SummaryList'

import {
  buildQaReviewHref,
  buildWorklistHref,
  getQaDecisionErrorMessage,
  qaDecisions,
} from '../_lib/qaDecisions'
import { clearQaDecision, useSavedQaDecision } from '../_lib/qaDecisionStorage'

import styles from './ConfirmQaDecisionControls.module.scss'

export type ConfirmQaDecisionControlsProps = {
  recordId: number
  decision: QaDecision
}

/**
 * Records the decision saved on the review page, then returns to the worklist. Without a saved
 * decision of this kind, such as when opened from a link, the user is sent back to the review page.
 */
export const ConfirmQaDecisionControls = ({
  recordId,
  decision,
}: ConfirmQaDecisionControlsProps) => {
  const router = useRouter()
  const { isClient, saved } = useSavedQaDecision(recordId)
  const [submitError, setSubmitError] = useState<string>()
  const [submitting, setSubmitting] = useState(false)
  // Set when the saved decision is cleared on the way out, so that isn't mistaken for arriving
  // without one.
  const [leaving, setLeaving] = useState(false)
  const reviewHref = buildQaReviewHref(recordId)
  const hasSaved = saved?.decision === decision

  console.log({ isClient, saved, decision, hasSaved, recordId })

  const { confirmLabel, decidedAction } = qaDecisions[decision]

  useEffect(() => {
    if (isClient && !hasSaved && !leaving) {
      router.replace(reviewHref)
    }
  }, [isClient, hasSaved, leaving, reviewHref, router])

  const leave = () => {
    setLeaving(true)
    clearQaDecision(recordId)
  }

  const confirm = async () => {
    if (!saved || !hasSaved) {
      return
    }

    setSubmitError(undefined)
    setSubmitting(true)
    try {
      const { error, response } = await decideQaReview({
        path: { recordId },
        body: { decision: saved.decision, details: saved.details },
      })
      if (response?.ok) {
        leave()
        router.push(buildWorklistHref(decidedAction))
        return
      }
      setSubmitError(getQaDecisionErrorMessage(response?.status, error))
    } catch {
      setSubmitError(getQaDecisionErrorMessage(undefined, undefined))
    } finally {
      setSubmitting(false)
    }
  }

  return (
    <>
      {hasSaved && saved.details && (
        <SummaryList variant="wide-value" className={styles['requested-change']}>
          <SummaryListRow
            label="Requested change"
            value={<div className={styles['requested-change__details']}>{saved.details}</div>}
          />
        </SummaryList>
      )}
      {submitError && <ErrorState>{submitError}</ErrorState>}
      <ButtonGroup>
        <Button variant="cta" disabled={!hasSaved || submitting} onClick={() => void confirm()}>
          {confirmLabel}
        </Button>
        <Button elementType={Link} href={buildWorklistHref()} onClick={leave} variant="secondary">
          Cancel
        </Button>
      </ButtonGroup>
    </>
  )
}
