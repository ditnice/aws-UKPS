import { cleanup, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { redirect } from 'next/navigation'
import { Component, PropsWithChildren } from 'react'
import { beforeEach, describe, expect, it, onTestFinished, vi } from 'vitest'

import { buildViewUserDetailsHref } from '../details/navigation'

import { resetUserMfaAction, ResetUserMfaActionResult } from './resetUserMfaAction'
import ResetUserMfaControls from './ResetUserMfaControls'

vi.mock('./resetUserMfaAction', () => ({
  resetUserMfaAction: vi.fn(),
}))

const mockReset = (result: ResetUserMfaActionResult) =>
  vi.mocked(resetUserMfaAction).mockResolvedValue(result)

const getResetButton = () => screen.getByRole('button', { name: 'Reset authenticator' })
const getCancelLink = () => screen.getByRole('link', { name: 'Cancel' })
const getActionError = () => screen.queryByTestId('action-error')
const getUnknownOutcome = () => screen.queryByTestId('action-unknown-outcome')

class ErrorBoundary extends Component<
  PropsWithChildren<{ onError: (error: unknown) => void }>,
  { hasError: boolean }
> {
  state = { hasError: false }
  static getDerivedStateFromError = () => ({ hasError: true })
  componentDidCatch(error: unknown) {
    this.props.onError(error)
  }
  render() {
    return this.state.hasError ? null : this.props.children
  }
}

let user: ReturnType<typeof userEvent.setup>

beforeEach(() => {
  user = userEvent.setup()
  mockReset({ status: 'error' })
  render(<ResetUserMfaControls organisationId={12} userId={34} />)
})

describe('ResetUserMfaControls', () => {
  it('does not render an error by default', () => {
    expect(getActionError()).toBeNull()
  })

  it('resets the MFA of the user', async () => {
    await user.click(getResetButton())

    expect(resetUserMfaAction).toHaveBeenCalledExactlyOnceWith({ organisationId: 12, userId: 34 })
  })

  it('disables the reset button while the reset is in progress', async () => {
    let resolve: (result: ResetUserMfaActionResult) => void = () => {}
    vi.mocked(resetUserMfaAction).mockReturnValue(
      new Promise((r) => {
        resolve = r
      }),
    )

    await user.click(getResetButton())

    expect(getResetButton()).toBeDisabled()
    expect(getActionError()).toBeNull()

    resolve({ status: 'error' })
    await waitFor(() => expect(getResetButton()).toBeEnabled())
  })

  it('shows an error and re-enables the button on failure', async () => {
    mockReset({ status: 'error' })

    await user.click(getResetButton())

    await waitFor(() => expect(getResetButton()).toBeEnabled())
    expect(getActionError()).toBeInTheDocument()
  })

  it('warns the reset may have happened when the action throws, until retried', async () => {
    vi.mocked(resetUserMfaAction).mockRejectedValueOnce(new Error('network failure'))

    await user.click(getResetButton())

    await waitFor(() => expect(getUnknownOutcome()).toBeInTheDocument())
    expect(getActionError()).toBeNull()
    expect(getResetButton()).toBeEnabled()

    await user.click(getResetButton())

    await waitFor(() => expect(getActionError()).toBeInTheDocument())
    expect(getUnknownOutcome()).toBeNull()
  })

  it('leaves redirects for Next.js to handle', async () => {
    cleanup()
    const consoleError = vi.spyOn(console, 'error').mockImplementation(() => {})
    onTestFinished(() => consoleError.mockRestore())
    const onError = vi.fn()
    const href = buildViewUserDetailsHref({ organisationId: 12, userId: 34, mfaReset: 'emailSent' })
    vi.mocked(resetUserMfaAction).mockImplementationOnce(async () => redirect(href))
    render(
      <ErrorBoundary onError={onError}>
        <ResetUserMfaControls organisationId={12} userId={34} />
      </ErrorBoundary>,
    )

    await user.click(getResetButton())

    await waitFor(() =>
      expect(onError).toHaveBeenCalledExactlyOnceWith(
        expect.objectContaining({ digest: expect.stringContaining(href) }),
      ),
    )
    expect(getUnknownOutcome()).toBeNull()
  })

  it('links cancel to the user details', () => {
    expect(getCancelLink()).toHaveAttribute(
      'href',
      buildViewUserDetailsHref({ organisationId: 12, userId: 34 }),
    )
  })
})
