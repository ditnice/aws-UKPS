import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { decideQaReview } from '@/client/generated'
import type { QaDecision } from '@/client/generated'
import { router } from '@/test-utils/nextNavigation'

import { qaDecisionErrorMessages } from '../_lib/qaDecisions'
import { loadQaDecision, saveQaDecision } from '../_lib/qaDecisionStorage'

import { ConfirmQaDecisionControls } from './ConfirmQaDecisionControls'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

vi.mock('@/client/generated', () => ({
  decideQaReview: vi.fn(),
}))

type DecideResult = Awaited<ReturnType<typeof decideQaReview>>

const mockDecide = (result: { status: number; error?: unknown }) =>
  vi.mocked(decideQaReview).mockResolvedValue({
    error: result.error,
    response: new Response(null, { status: result.status }),
  } as DecideResult)

let user: ReturnType<typeof userEvent.setup>

beforeEach(() => {
  user = userEvent.setup()
  mockDecide({ status: 200 })
  saveQaDecision(42, { decision: 'Reject', details: 'Missing indication' })
})

afterEach(() => {
  sessionStorage.clear()
})

const renderConfirm = (decision: QaDecision = 'Reject') =>
  render(<ConfirmQaDecisionControls recordId={42} decision={decision} />)

const confirmButton = (name = 'Reject record') => screen.getByRole('button', { name })
const requestedChange = () =>
  screen.queryByText('Requested change', { selector: 'dt' })?.nextElementSibling

describe('ConfirmQaDecisionControls', () => {
  it('shows the requested changes that were saved', () => {
    renderConfirm()

    expect(requestedChange()).toHaveTextContent('Missing indication')
  })

  it('shows no requested changes for an approval without any', () => {
    saveQaDecision(42, { decision: 'Approve' })

    renderConfirm('Approve')

    expect(requestedChange()).toBeUndefined()
  })

  it.each([
    ['Approve', 'Approve record'],
    ['ApproveWithChanges', 'Confirm'],
    ['Reject', 'Reject record'],
  ] as const)('labels the button for %s as "%s"', (decision, label) => {
    saveQaDecision(42, { decision, details: 'Details' })

    renderConfirm(decision)

    expect(confirmButton(label)).toBeEnabled()
  })

  it.each([
    ['Approve', undefined, 'approved'],
    ['ApproveWithChanges', 'Fix the brand name', 'approved-with-changes'],
    ['Reject', 'Missing indication', 'rejected'],
  ] as const)(
    'records %s with the saved decision and returns to the worklist with the %s banner',
    async (decision, details, action) => {
      saveQaDecision(42, { decision, details })
      renderConfirm(decision)

      await user.click(
        screen.getByRole('button', { name: /^(Approve record|Confirm|Reject record)$/ }),
      )

      expect(decideQaReview).toHaveBeenCalledExactlyOnceWith({
        path: { recordId: 42 },
        body: { decision, details },
      })
      await waitFor(() => {
        expect(router.push).toHaveBeenCalledExactlyOnceWith(`/portal/worklist?action=${action}`)
      })
      expect(loadQaDecision(42)).toBeUndefined()
      expect(screen.queryByRole('alert')).not.toBeInTheDocument()
      // Clearing the saved decision must not send the user back to the review page instead.
      expect(router.replace).not.toHaveBeenCalled()
    },
  )

  it('sends the user to the review page when there is no saved decision', async () => {
    sessionStorage.clear()

    renderConfirm()

    await waitFor(() => {
      expect(router.replace).toHaveBeenCalledExactlyOnceWith('/portal/worklist/42/review')
    })
    expect(confirmButton()).toBeDisabled()
  })

  it('sends the user to the review page when the saved decision is a different one', async () => {
    saveQaDecision(42, { decision: 'Approve' })

    renderConfirm('Reject')

    await waitFor(() => {
      expect(router.replace).toHaveBeenCalledExactlyOnceWith('/portal/worklist/42/review')
    })
    expect(confirmButton()).toBeDisabled()
    expect(requestedChange()).toBeUndefined()
  })

  it('does not record anything when the button is used without a saved decision', async () => {
    sessionStorage.clear()
    renderConfirm()

    await user.click(confirmButton())

    expect(decideQaReview).not.toHaveBeenCalled()
  })

  it.each([
    ['the record is no longer in QA review', 409, { code: 'not_in_qa_review' }, 'notInQaReview'],
    ['another reviewer decided first', 409, { code: 'record_changed' }, 'recordChanged'],
    ['a bad request', 400, { errors: { Details: ['Required'] } }, 'failed'],
    ['an unexpected failure', 500, {}, 'failed'],
  ] as const)(
    'explains when %s and keeps the saved decision',
    async (_, status, error, message) => {
      mockDecide({ status, error })
      renderConfirm()

      await user.click(confirmButton())

      expect(await screen.findByRole('alert')).toHaveTextContent(qaDecisionErrorMessages[message])
      expect(router.push).not.toHaveBeenCalled()
      expect(confirmButton()).toBeEnabled()
      expect(loadQaDecision(42)).toBeDefined()
    },
  )

  it('shows an error when the request cannot be sent', async () => {
    vi.mocked(decideQaReview).mockRejectedValue(new Error('offline'))
    renderConfirm()

    await user.click(confirmButton())

    expect(await screen.findByRole('alert')).toHaveTextContent(qaDecisionErrorMessages.failed)
  })

  it('leaves an organisation mismatch to the central organisation handling', async () => {
    mockDecide({ status: 409, error: { code: 'SelectedOrganisationMismatch', organisationId: 7 } })
    renderConfirm()

    await user.click(confirmButton())

    await waitFor(() => {
      expect(confirmButton()).toBeEnabled()
    })
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
    expect(router.push).not.toHaveBeenCalled()
  })

  it('clears a previous error when confirming again', async () => {
    mockDecide({ status: 409, error: { code: 'record_changed' } })
    renderConfirm()
    await user.click(confirmButton())
    await screen.findByRole('alert')

    mockDecide({ status: 200 })
    await user.click(confirmButton())

    await waitFor(() => {
      expect(router.push).toHaveBeenCalledOnce()
    })
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('disables the button while the request is pending', async () => {
    let resolveRequest!: (value: DecideResult) => void
    vi.mocked(decideQaReview).mockReturnValue(
      new Promise<DecideResult>((resolve) => {
        resolveRequest = resolve
      }) as ReturnType<typeof decideQaReview>,
    )
    renderConfirm()

    await user.click(confirmButton())

    expect(confirmButton()).toBeDisabled()
    resolveRequest({ error: {}, response: new Response(null, { status: 500 }) } as DecideResult)
    await waitFor(() => {
      expect(confirmButton()).toBeEnabled()
    })
  })

  it('links Cancel back to the worklist and forgets the saved decision', async () => {
    renderConfirm()

    const cancel = screen.getByRole('link', { name: 'Cancel' })
    expect(cancel).toHaveAttribute('href', '/portal/worklist')
    await user.click(cancel)

    expect(loadQaDecision(42)).toBeUndefined()
    expect(router.replace).not.toHaveBeenCalled()
  })
})
