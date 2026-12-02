import type { QaDecision } from '@/client/generated'

type QaDecisionDefinition = {
  /** The radio's label on the review page. */
  label: string
  /** The folder of this decision's confirmation page, under the review page. */
  path: string
  /** Label of the details box. Only decisions that ask for changes have one. */
  detailsLabel?: string
  /** Shown when the details box is left empty. */
  detailsError?: string
}

export const qaDecisions: Record<QaDecision, QaDecisionDefinition> = {
  Approve: {
    label: 'Approve - No changes required',
    path: 'approve',
  },
  ApproveWithChanges: {
    label: 'Approve - Request changes',
    path: 'approve-with-changes',
    detailsLabel: 'Provide details of the requested record changes.',
    detailsError: 'You must provide additional details of the requested record changes',
  },
  Reject: {
    label: 'Reject - Request changes',
    path: 'reject',
    detailsLabel: 'Provide details of the required record changes.',
    detailsError: 'You must provide additional details of the required record changes',
  },
}

/** The decisions in the order the review page offers them. */
export const qaDecisionOrder = Object.keys(qaDecisions) as QaDecision[]

export const missingDecisionError = 'Select an option'

/** The review page, or with a decision, that decision's confirmation page. */
export const buildQaReviewHref = (recordId: number, decision?: QaDecision) =>
  `/portal/worklist/${recordId}/review${decision ? `/confirm/${qaDecisions[decision].path}` : ''}`
