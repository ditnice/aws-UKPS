import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { router } from '@/test-utils/nextNavigation'

import { loadQaDecision, saveQaDecision } from '../_lib/qaDecisionStorage'

import { QaDecisionForm } from './QaDecisionForm'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

let user: ReturnType<typeof userEvent.setup>

beforeEach(() => {
  user = userEvent.setup()
})

afterEach(() => {
  sessionStorage.clear()
  vi.restoreAllMocks()
})

const legend = 'Quality assurance decision'
const approveLabel = 'Approve - No changes required'
const approveWithChangesLabel = 'Approve - Request changes'
const rejectLabel = 'Reject - Request changes'
const requestedDetailsLabel = 'Provide details of the requested record changes.'
const requiredDetailsLabel = 'Provide details of the required record changes.'
const missingDecisionError = 'Select an option'
const requestedDetailsError = 'You must provide additional details of the requested record changes'
const requiredDetailsError = 'You must provide additional details of the required record changes'

const renderForm = () => render(<QaDecisionForm recordId={42} />)

const continueButton = () => screen.getByRole('button', { name: 'Continue' })
const chooseDecision = (label: string) => user.click(screen.getByRole('radio', { name: label }))
const detailsBox = (label: string) => screen.getByRole('textbox', { name: label })
const queryDetailsBox = () => screen.queryByRole('textbox')

describe('QaDecisionForm', () => {
  it('asks for the decision under a sub-heading, with every option unselected', () => {
    renderForm()

    expect(screen.getByRole('group', { name: legend })).toBeInTheDocument()
    expect(screen.getByRole('heading', { level: 2, name: legend })).toBeInTheDocument()
    expect(screen.getAllByRole('radio').map((radio) => radio.getAttribute('value'))).toEqual([
      'Approve',
      'ApproveWithChanges',
      'Reject',
    ])
    for (const radio of screen.getAllByRole('radio')) {
      expect(radio).not.toBeChecked()
    }
  })

  it('shows an error without continuing when Continue is clicked without a decision', async () => {
    renderForm()

    await user.click(continueButton())

    expect(screen.getByText(missingDecisionError)).toBeInTheDocument()
    expect(loadQaDecision(42)).toBeUndefined()
    expect(router.push).not.toHaveBeenCalled()
  })

  it('clears the error when a decision is selected', async () => {
    renderForm()
    await user.click(continueButton())

    await chooseDecision(approveLabel)

    expect(screen.getByRole('radio', { name: approveLabel })).toBeChecked()
    expect(screen.queryByText(missingDecisionError)).not.toBeInTheDocument()
  })

  it('only reveals a details box for the decisions that request changes', async () => {
    renderForm()
    expect(queryDetailsBox()).not.toBeInTheDocument()

    await chooseDecision(approveWithChangesLabel)
    expect(detailsBox(requestedDetailsLabel)).toBeInTheDocument()

    await chooseDecision(rejectLabel)
    expect(detailsBox(requiredDetailsLabel)).toBeInTheDocument()
    expect(screen.queryByRole('textbox', { name: requestedDetailsLabel })).not.toBeInTheDocument()

    await chooseDecision(approveLabel)
    expect(queryDetailsBox()).not.toBeInTheDocument()
  })

  it('saves approval and continues to its confirmation page', async () => {
    renderForm()

    await chooseDecision(approveLabel)
    await user.click(continueButton())

    expect(loadQaDecision(42)).toEqual({ decision: 'Approve' })
    expect(router.push).toHaveBeenCalledExactlyOnceWith(
      '/portal/worklist/42/review/confirm/approve',
    )
  })

  it.each([
    [
      'approval with changes',
      approveWithChangesLabel,
      requestedDetailsLabel,
      'ApproveWithChanges',
      '/portal/worklist/42/review/confirm/approve-with-changes',
    ],
    [
      'rejection',
      rejectLabel,
      requiredDetailsLabel,
      'Reject',
      '/portal/worklist/42/review/confirm/reject',
    ],
  ] as const)(
    'saves %s with its details, trimmed, and continues to its confirmation page',
    async (_, label, detailsLabel, decision, href) => {
      renderForm()

      await chooseDecision(label)
      await user.type(detailsBox(detailsLabel), '  Missing indication  ')
      await user.click(continueButton())

      expect(loadQaDecision(42)).toEqual({ decision, details: 'Missing indication' })
      expect(router.push).toHaveBeenCalledExactlyOnceWith(href)
    },
  )

  it.each([
    ['approval with changes', approveWithChangesLabel, requestedDetailsError, ''],
    ['approval with changes', approveWithChangesLabel, requestedDetailsError, '   '],
    ['rejection', rejectLabel, requiredDetailsError, ''],
    ['rejection', rejectLabel, requiredDetailsError, '   '],
  ] as const)(
    'asks for the details without continuing when %s is chosen with %j',
    async (_, label, error, details) => {
      renderForm()
      await chooseDecision(label)
      if (details) {
        await user.type(screen.getByRole('textbox'), details)
      }

      await user.click(continueButton())

      expect(screen.getByText(error)).toBeInTheDocument()
      expect(loadQaDecision(42)).toBeUndefined()
      expect(router.push).not.toHaveBeenCalled()
    },
  )

  it('clears the details error once the user types', async () => {
    renderForm()
    await chooseDecision(rejectLabel)
    await user.click(continueButton())
    expect(screen.getByText(requiredDetailsError)).toBeInTheDocument()

    await user.type(detailsBox(requiredDetailsLabel), 'A')

    expect(screen.queryByText(requiredDetailsError)).not.toBeInTheDocument()
  })

  it('does not save details typed for a decision that is then changed to approval', async () => {
    renderForm()
    await chooseDecision(rejectLabel)
    await user.type(detailsBox(requiredDetailsLabel), 'Some details')

    await chooseDecision(approveLabel)
    await user.click(continueButton())

    expect(loadQaDecision(42)).toEqual({ decision: 'Approve' })
    expect(loadQaDecision(42)?.details).toBeUndefined()
  })

  it('shows the decision saved earlier, with its details', () => {
    saveQaDecision(42, { decision: 'Reject', details: 'Funding paused' })

    renderForm()

    expect(screen.getByRole('radio', { name: rejectLabel })).toBeChecked()
    expect(detailsBox(requiredDetailsLabel)).toHaveValue('Funding paused')
  })

  it('does not show a decision saved for another record', () => {
    saveQaDecision(43, { decision: 'Approve' })

    renderForm()

    for (const radio of screen.getAllByRole('radio')) {
      expect(radio).not.toBeChecked()
    }
  })

  it('shows an error without continuing when the decision cannot be saved', async () => {
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('blocked')
    })
    renderForm()

    await chooseDecision(approveLabel)
    await user.click(continueButton())

    expect(screen.getByRole('alert')).toHaveTextContent('There was a problem saving your decision')
    expect(router.push).not.toHaveBeenCalled()
  })
})
