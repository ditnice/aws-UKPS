import type { QaDecision } from '@/client/generated'
import { getOrganisationSelectionHref } from '@/lib/auth/routing'

/** The `?action=` the worklist shows once a decision has been made. */
export type QaDecidedAction = 'approved' | 'approved-with-changes' | 'rejected'

type QaDecisionDefinition = {
  /** The radio's label on the review page. */
  label: string
  /** The URL segment of this decision's confirmation page, under the review page. */
  path: string
  /** Label of the details box. Only decisions that ask for changes have one. */
  detailsLabel?: string
  /** Shown when the details box is left empty. */
  detailsError?: string
  /** Heading of the confirmation page. */
  confirmHeading: string
  /** Text under the confirmation heading, for a decision with no details to show. */
  confirmIntro?: string
  /** Label of the button on the confirmation page that makes the decision. */
  confirmLabel: string
  /** The banner the worklist shows once the decision is made. */
  decidedAction: QaDecidedAction
}

export const qaDecisions: Record<QaDecision, QaDecisionDefinition> = {
  Approve: {
    label: 'Approve - No changes required',
    path: 'approve',
    confirmHeading: 'Confirm record approval',
    confirmIntro:
      'You are about to approve this record. After approval, this information will be shown to horizon scanning users.',
    confirmLabel: 'Approve record',
    decidedAction: 'approved',
  },
  ApproveWithChanges: {
    label: 'Approve - Request changes',
    path: 'approve-with-changes',
    detailsLabel: 'Provide details of the requested record changes.',
    detailsError: 'You must provide additional details of the requested record changes',
    confirmHeading: 'Confirm record approval and requested changes',
    confirmLabel: 'Confirm',
    decidedAction: 'approved-with-changes',
  },
  Reject: {
    label: 'Reject - Request changes',
    path: 'reject',
    detailsLabel: 'Provide details of the required record changes.',
    detailsError: 'You must provide additional details of the required record changes',
    confirmHeading: 'Confirm record rejection and required changes',
    confirmLabel: 'Reject record',
    decidedAction: 'rejected',
  },
}

/** The decisions in the order the review page offers them. */
export const qaDecisionOrder = Object.keys(qaDecisions) as QaDecision[]

export const missingDecisionError = 'Select an option'

/** The review page, or with a decision, that decision's confirmation page. */
export const buildQaReviewHref = (recordId: number, decision?: QaDecision) =>
  `/portal/worklist/${recordId}/review${decision ? `/confirm/${qaDecisions[decision].path}` : ''}`

/** The worklist, or with an action, the worklist showing that action's banner. */
export const buildWorklistHref = (action?: QaDecidedAction) =>
  `/portal/worklist${action ? `?action=${action}` : ''}`

export const qaDecisionErrorMessages = {
  notInQaReview:
    'This record is no longer waiting for QA review. Return to the worklist to see what is waiting.',
  recordChanged:
    'This record was updated by someone else while you were deciding. Please try again.',
  failed: 'There was a problem saving your decision. Please try again later.',
} as const

/**
 * The message to show when a decision fails, or undefined when the client is already sending the
 * user to select or switch organisation.
 */
export const getQaDecisionErrorMessage = (
  status: number | undefined,
  error: unknown,
): string | undefined => {
  const problem = error && typeof error === 'object' ? (error as { code?: unknown }) : null

  if (getOrganisationSelectionHref(problem, undefined)) {
    return undefined
  }

  if (status === 409 && problem?.code === 'not_in_qa_review') {
    return qaDecisionErrorMessages.notInQaReview
  }

  if (status === 409 && problem?.code === 'record_changed') {
    return qaDecisionErrorMessages.recordChanged
  }

  return qaDecisionErrorMessages.failed
}
