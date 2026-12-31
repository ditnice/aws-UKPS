import { act, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { errorMessages } from '@/lib/form/errorMessages'

import { resendMfaResetAction } from './resendMfaResetAction'
import { ResendMfaResetSection } from './ResendMfaResetSection'

import type { MfaResetRequestResult } from '../_components/sendMfaResetRequest'

vi.mock('./resendMfaResetAction', () => ({ resendMfaResetAction: vi.fn() }))

const buttonName = { name: 'Resend link' }

// One tick at a time, as each second's timer is only scheduled after a render.
const waitSeconds = (count: number) => {
  for (let i = 0; i < count; i++) {
    act(() => {
      vi.advanceTimersByTime(1000)
    })
  }
}

const clickResend = () =>
  act(async () => {
    fireEvent.click(screen.getByRole('button', buttonName))
  })

beforeEach(() => {
  vi.useFakeTimers()
  vi.mocked(resendMfaResetAction).mockReset()
  render(<ResendMfaResetSection email="name@example.com" />)
})

afterEach(() => {
  vi.useRealTimers()
})

describe('ResendMfaResetSection', () => {
  it('only offers a resend after 60 seconds', () => {
    expect(screen.getByText('in 60 seconds')).toBeInTheDocument()

    waitSeconds(59)
    expect(screen.queryByRole('button', buttonName)).not.toBeInTheDocument()
    expect(screen.getByRole('status')).toBeEmptyDOMElement()

    waitSeconds(1)
    expect(screen.getByRole('button', buttonName)).toBeEnabled()
    expect(screen.queryByText(/in \d+ seconds/)).not.toBeInTheDocument()
    expect(screen.getByRole('status')).toHaveTextContent('You can now request another link.')
  })

  it('restarts the cooldown and focuses the message after a resend', async () => {
    vi.mocked(resendMfaResetAction).mockResolvedValue({})
    waitSeconds(60)

    await clickResend()

    expect(resendMfaResetAction).toHaveBeenCalledOnce()
    expect(screen.getByText('in 60 seconds')).toBeInTheDocument()
    expect(screen.queryByRole('button', buttonName)).not.toBeInTheDocument()
    expect(document.activeElement).toHaveTextContent('name@example.com')
    expect(document.activeElement).not.toBe(document.body)
  })

  it('disables the button while resending', async () => {
    let resolve: (result: MfaResetRequestResult) => void = () => {}
    vi.mocked(resendMfaResetAction).mockReturnValue(
      new Promise((promiseResolve) => {
        resolve = promiseResolve
      }),
    )
    waitSeconds(60)

    await clickResend()
    expect(screen.getByRole('button', buttonName)).toBeDisabled()

    await act(async () => resolve({}))
    expect(screen.queryByRole('button', buttonName)).not.toBeInTheDocument()
  })

  it.each([
    ['returns an error', () => Promise.resolve({ error: errorMessages.mfaResetRequestFailed })],
    ['throws', () => Promise.reject(new Error('network'))],
  ])('shows an error and allows a retry when the request %s', async (_, outcome) => {
    vi.mocked(resendMfaResetAction).mockImplementationOnce(outcome).mockResolvedValueOnce({})
    waitSeconds(60)

    await clickResend()
    expect(screen.getByRole('alert')).toHaveTextContent(errorMessages.mfaResetRequestFailed)
    expect(screen.getByRole('button', buttonName)).toBeEnabled()

    await clickResend()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
    expect(screen.getByText('in 60 seconds')).toBeInTheDocument()
  })
})
