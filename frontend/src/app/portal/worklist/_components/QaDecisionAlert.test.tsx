import { cleanup, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { navigationState } from '@/test-utils/nextNavigation'

import { QaDecisionAlert } from './QaDecisionAlert'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

afterEach(cleanup)

describe('QaDecisionAlert', () => {
  it.each([
    [
      'approved',
      'Record approved',
      'This information will now be shown to horizon scanning users. The company who own this record will be notified.',
    ],
    [
      'approved-with-changes',
      'Record approved with requested changes',
      'This information will not be shown to horizon scanning users. The organisation who own this record will be notified of the required changes.',
    ],
    [
      'rejected',
      'Record rejected',
      'This information will not be shown to horizon scanning users. The organisation who own this record will be notified of the required changes.',
    ],
  ] as const)('confirms that the record was %s', (action, heading, text) => {
    // The alert is shown once, only when the URL carries the action
    navigationState.searchParams = new URLSearchParams({ action })

    render(<QaDecisionAlert action={action} />)

    expect(screen.getByRole('heading', { level: 3, name: heading })).toBeInTheDocument()
    expect(screen.getByText(text)).toBeInTheDocument()
  })

  it('shows nothing when the URL no longer carries the action', () => {
    render(<QaDecisionAlert action="approved" />)

    expect(screen.queryByRole('heading')).not.toBeInTheDocument()
  })
})
