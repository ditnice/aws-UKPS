import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { errorMessages } from '@/lib/form/errorMessages'
import { router, unstable_rethrow } from '@/test-utils/nextNavigation'

import { buildMyDetailsHref } from '../../navigation'

import { EnterPhoneNumberForm } from './EnterPhoneNumberForm'
import { smsMfaFlowPaths } from './flows'
import { renewSessionForAction } from './renewSessionForAction'
import { sendSmsMfaCode } from './smsMfaActions'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))
vi.mock('./smsMfaActions', () => ({ sendSmsMfaCode: vi.fn() }))
vi.mock('./renewSessionForAction', () => ({ renewSessionForAction: vi.fn() }))

const copy = {
  heading: 'Heading copy',
  intro: 'Intro copy',
  submitErrorFallback: 'Fallback error',
}

const submit = async (phoneNumber = '07123456789') => {
  const user = userEvent.setup()
  render(<EnterPhoneNumberForm flow="update" copy={copy} />)
  await user.type(screen.getByLabelText(/Phone number/i), phoneNumber)
  await user.click(screen.getByRole('button', { name: 'Continue' }))
}

describe('EnterPhoneNumberForm', () => {
  beforeEach(() => {
    vi.mocked(renewSessionForAction).mockResolvedValue(true)
  })

  it('renders flow-specific copy', () => {
    render(<EnterPhoneNumberForm flow="update" copy={copy} />)

    expect(screen.getByRole('heading', { name: 'Heading copy' })).toBeInTheDocument()
    expect(screen.getByText('Intro copy')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Back' })).toHaveAttribute('href', buildMyDetailsHref())
  })

  it('renews the session, then sends the code with the trimmed number', async () => {
    vi.mocked(sendSmsMfaCode).mockResolvedValue({ status: 'codeNotSent' })

    await submit('  07123456789  ')

    await waitFor(() => {
      expect(sendSmsMfaCode).toHaveBeenCalledExactlyOnceWith({
        flow: 'update',
        phoneNumber: '07123456789',
      })
    })
    expect(renewSessionForAction).toHaveBeenCalledExactlyOnceWith({
      router,
      returnTo: smsMfaFlowPaths.update.enterPhoneNumber,
    })
    expect(renewSessionForAction).toHaveBeenCalledBefore(vi.mocked(sendSmsMfaCode))
  })

  it.each([
    ['', errorMessages.personalPhoneRequired],
    ['123', errorMessages.phoneFormat],
  ])('does not send an invalid number: "%s"', async (phoneNumber, message) => {
    const user = userEvent.setup()
    render(<EnterPhoneNumberForm flow="update" copy={copy} />)
    if (phoneNumber) await user.type(screen.getByLabelText(/Phone number/i), phoneNumber)
    await user.click(screen.getByRole('button', { name: 'Continue' }))

    expect(await screen.findByText(message)).toBeVisible()
    expect(sendSmsMfaCode).not.toHaveBeenCalled()
  })

  it('does not send the code when the session cannot be renewed', async () => {
    vi.mocked(renewSessionForAction).mockResolvedValue(false)

    await submit()

    expect(await screen.findByText('Fallback error')).toBeVisible()
    expect(sendSmsMfaCode).not.toHaveBeenCalled()
  })

  it('shows a field error when the number is refused', async () => {
    vi.mocked(sendSmsMfaCode).mockResolvedValue({ status: 'invalidPhoneNumber' })

    await submit()

    expect(await screen.findByText(errorMessages.phoneFormat)).toBeVisible()
    expect(screen.queryByText('Fallback error')).not.toBeInTheDocument()
  })

  it.each([
    ['tooManyRequests', errorMessages.tooManyMfaCodeRequests],
    ['codeNotSent', 'Fallback error'],
    ['error', 'Fallback error'],
  ] as const)('shows an error when the result is %s', async (status, message) => {
    vi.mocked(sendSmsMfaCode).mockResolvedValue({ status })

    await submit()

    expect(await screen.findByText(message)).toBeVisible()
  })

  it('shows the fallback error when the action throws', async () => {
    vi.mocked(sendSmsMfaCode).mockRejectedValue(new Error('network'))

    await submit()

    expect(await screen.findByText('Fallback error')).toBeVisible()
  })

  it('sends the code once when submitted again while sending', async () => {
    let resolve: (result: { status: 'codeNotSent' }) => void = () => {}
    vi.mocked(sendSmsMfaCode).mockReturnValue(
      new Promise((r) => {
        resolve = r
      }),
    )
    const user = userEvent.setup()
    render(<EnterPhoneNumberForm flow="update" copy={copy} />)
    await user.type(screen.getByLabelText(/Phone number/i), '07123456789')
    const button = screen.getByRole('button', { name: 'Continue' })

    await user.click(button)
    await waitFor(() => {
      expect(button).toBeDisabled()
    })
    // A disabled button ignores clicks, so submit the form directly (e.g. Enter in the field).
    fireEvent.submit(screen.getByLabelText(/Phone number/i))
    resolve({ status: 'codeNotSent' })

    expect(await screen.findByText('Fallback error')).toBeVisible()
    expect(sendSmsMfaCode).toHaveBeenCalledOnce()
    expect(button).toBeEnabled()
  })

  it('lets the redirect after sending the code through', async () => {
    const redirectError = new Error('redirected')
    vi.mocked(sendSmsMfaCode).mockRejectedValue(redirectError)

    await submit()

    await waitFor(() => {
      expect(unstable_rethrow).toHaveBeenCalledWith(redirectError)
    })
  })
})
