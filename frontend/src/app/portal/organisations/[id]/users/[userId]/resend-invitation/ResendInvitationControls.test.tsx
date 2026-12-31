import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { buildOrganisationHref } from '../../../navigation'

import { resendInvitationAction, type ResendInvitationActionResult } from './resendInvitationAction'
import ResendInvitationControls from './ResendInvitationControls'

vi.mock('./resendInvitationAction', () => ({ resendInvitationAction: vi.fn() }))

const getResendButton = () => screen.getByRole('button', { name: 'Resend invitation' })

beforeEach(() => {
  render(<ResendInvitationControls organisationId={12} userId={34} />)
})

describe('ResendInvitationControls', () => {
  it('links cancel to the organisation', () => {
    expect(screen.getByRole('link', { name: 'Cancel' })).toHaveAttribute(
      'href',
      buildOrganisationHref({ organisationId: 12 }),
    )
    expect(screen.queryByRole('alert')).toBeNull()
  })

  it('disables the button while the resend is in progress', async () => {
    let resolve: (result: ResendInvitationActionResult) => void = () => {}
    vi.mocked(resendInvitationAction).mockReturnValue(
      new Promise((r) => {
        resolve = r
      }),
    )

    await userEvent.click(getResendButton())

    expect(resendInvitationAction).toHaveBeenCalledExactlyOnceWith({
      organisationId: 12,
      userId: 34,
    })
    expect(getResendButton()).toBeDisabled()

    resolve({ status: 'error' })
    await waitFor(() => expect(getResendButton()).toBeEnabled())
  })

  it.each([
    ['setupNotPending', 'They should sign in to finish any remaining setup'],
    ['emailNotSent', 'Any link sent previously no longer works'],
    ['unknownOutcome', 'the invitation may have been sent'],
    ['error', 'An error occurred'],
  ] as const)('explains a %s failure', async (status, message) => {
    vi.mocked(resendInvitationAction).mockResolvedValue({ status })

    await userEvent.click(getResendButton())

    expect(await screen.findByRole('alert')).toHaveTextContent(message)
  })

  it('warns the invitation may have been sent when the action throws', async () => {
    vi.mocked(resendInvitationAction).mockRejectedValue(new Error('network failure'))

    await userEvent.click(getResendButton())

    expect(await screen.findByRole('alert')).toHaveTextContent('the invitation may have been sent')
  })
})
