import { render, screen } from '@testing-library/react'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { getUsersMe } from '@/client/generated'
import type { UserRole } from '@/client/generated'

import QaConfirmPage from './page'

vi.mock('@/client/generated', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/client/generated')>()

  return {
    ...actual,
    getUsersMe: vi.fn(),
  }
})

vi.mock('@/client/server-api', () => ({
  createServerApiClient: vi.fn(() => Promise.resolve({})),
}))

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

vi.mock('../../_components/ConfirmQaDecisionControls', () => ({
  ConfirmQaDecisionControls: ({ recordId, decision }: { recordId: number; decision: string }) => (
    <div data-testid="confirm-controls">
      {decision} for record {recordId}
    </div>
  ),
}))

function mockCurrentUser(userRole: UserRole) {
  vi.mocked(getUsersMe).mockResolvedValue({
    data: { userId: 1, userRole },
    error: undefined,
  } as never)
}

async function renderPage(decision = 'approve', recordId = '42') {
  render(await QaConfirmPage({ params: Promise.resolve({ recordId, decision }) }))
}

beforeEach(() => {
  vi.clearAllMocks()
  mockCurrentUser('Super')
})

describe('QaConfirmPage', () => {
  it.each([
    ['approve', 'Confirm record approval', 'Approve'],
    ['approve-with-changes', 'Confirm record approval and requested changes', 'ApproveWithChanges'],
    ['reject', 'Confirm record rejection and required changes', 'Reject'],
  ] as const)(
    'confirms the %s decision under the heading "%s"',
    async (path, heading, decision) => {
      await renderPage(path)

      expect(screen.getByRole('heading', { level: 1, name: heading })).toBeVisible()
      expect(screen.getByTestId('confirm-controls')).toHaveTextContent(`${decision} for record 42`)
    },
  )

  it.each(['approve-with-changes', 'reject'])(
    'does not show the approval text for %s',
    async (path) => {
      await renderPage(path)

      expect(screen.queryByText(/You are about to approve this record/)).not.toBeInTheDocument()
    },
  )

  it('tells the user what approving does', async () => {
    await renderPage('approve')

    expect(
      screen.getByText(
        'You are about to approve this record. After approval, this information will be shown to horizon scanning users.',
      ),
    ).toBeVisible()
  })

  it('links Back to the review page of the record', async () => {
    await renderPage('reject', '58')

    expect(screen.getByRole('link', { name: 'Back' })).toHaveAttribute(
      'href',
      '/portal/worklist/58/review',
    )
  })

  it.each([
    ['an unknown decision', 'banana', '42'],
    ['a decision in the wrong case', 'Approve', '42'],
    ['a record id that is not a number', 'approve', 'abc'],
    ['a record id of zero', 'approve', '0'],
  ])('is not found for %s, without asking the API', async (_, decision, recordId) => {
    await expect(renderPage(decision, recordId)).rejects.toThrow('NEXT_NOT_FOUND')

    expect(getUsersMe).not.toHaveBeenCalled()
  })

  it.each<UserRole>(['Champion', 'Standard'])(
    'tells a %s user they are not permitted and does not show the controls',
    async (userRole) => {
      mockCurrentUser(userRole)

      await renderPage()

      expect(screen.getByRole('alert')).toHaveTextContent(
        'The current user is not permitted to view this page.',
      )
      expect(screen.queryByTestId('confirm-controls')).not.toBeInTheDocument()
    },
  )

  it('shows an error and no controls when the current user cannot be loaded', async () => {
    vi.mocked(getUsersMe).mockResolvedValue({ data: undefined, error: {} } as never)

    await renderPage()

    expect(screen.getByRole('alert')).toHaveTextContent(
      'There was a problem retrieving the current user.',
    )
    expect(screen.queryByTestId('confirm-controls')).not.toBeInTheDocument()
  })
})
