import { describe, expect, it } from 'vitest'

import {
  buildQaReviewHref,
  buildWorklistHref,
  getQaDecisionErrorMessage,
  qaDecisionErrorMessages,
  qaDecisionOrder,
  qaDecisions,
} from './qaDecisions'

describe('qaDecisions', () => {
  it('offers the decisions in the order approve, approve with changes, reject', () => {
    expect(qaDecisionOrder).toEqual(['Approve', 'ApproveWithChanges', 'Reject'])
  })

  it('gives each decision its own confirmation path and banner', () => {
    const decisions = Object.values(qaDecisions)

    expect(new Set(decisions.map((decision) => decision.path)).size).toBe(decisions.length)
    expect(new Set(decisions.map((decision) => decision.decidedAction)).size).toBe(decisions.length)
  })

  it('does not ask for details when approving without changes', () => {
    expect(qaDecisions.Approve.detailsLabel).toBeUndefined()
    expect(qaDecisions.Approve.detailsError).toBeUndefined()
  })

  it.each(['ApproveWithChanges', 'Reject'] as const)(
    'asks for details, with an error for leaving them out, when the decision is %s',
    (decision) => {
      expect(qaDecisions[decision].detailsLabel).toBeTruthy()
      expect(qaDecisions[decision].detailsError).toBeTruthy()
    },
  )
})

describe('buildQaReviewHref', () => {
  it('links to the review page without a decision', () => {
    expect(buildQaReviewHref(42)).toBe('/portal/worklist/42/review')
  })

  it.each([
    ['Approve', '/portal/worklist/42/review/confirm/approve'],
    ['ApproveWithChanges', '/portal/worklist/42/review/confirm/approve-with-changes'],
    ['Reject', '/portal/worklist/42/review/confirm/reject'],
  ] as const)('links to the confirmation page for %s', (decision, href) => {
    expect(buildQaReviewHref(42, decision)).toBe(href)
  })
})

describe('buildWorklistHref', () => {
  it('links to the worklist without an action', () => {
    expect(buildWorklistHref()).toBe('/portal/worklist')
  })

  it.each(['approved', 'approved-with-changes', 'rejected'] as const)(
    'links to the worklist with the %s banner',
    (action) => {
      expect(buildWorklistHref(action)).toBe(`/portal/worklist?action=${action}`)
    },
  )
})

describe('getQaDecisionErrorMessage', () => {
  it.each([
    ['the record is no longer in QA review', 409, { code: 'not_in_qa_review' }, 'notInQaReview'],
    ['another reviewer decided first', 409, { code: 'record_changed' }, 'recordChanged'],
    ['an unknown conflict', 409, { code: 'something_else' }, 'failed'],
    ['a bad request', 400, { errors: { Details: ['Required'] } }, 'failed'],
    ['a missing record', 404, {}, 'failed'],
    ['an unexpected failure', 500, {}, 'failed'],
    ['a request that could not be sent', undefined, undefined, 'failed'],
  ] as const)('explains %s', (_, status, error, message) => {
    expect(getQaDecisionErrorMessage(status, error)).toBe(qaDecisionErrorMessages[message])
  })

  it('leaves an organisation mismatch to the central organisation handling', () => {
    expect(
      getQaDecisionErrorMessage(409, { code: 'SelectedOrganisationMismatch', organisationId: 7 }),
    ).toBeUndefined()
  })
})
