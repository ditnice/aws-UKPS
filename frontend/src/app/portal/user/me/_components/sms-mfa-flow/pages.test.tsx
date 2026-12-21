import { render, screen } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'

import { requireStepUp } from '@/lib/auth/step-up/stepUpToken'
import { redirect } from '@/test-utils/nextNavigation'

import AddCheckYourPhone from '../../add-mfa/sms/check-your-phone/page'
import AddEnterPhoneNumber from '../../add-mfa/sms/enter-phone-number/page'
import AddSmsMfa from '../../add-mfa/sms/page'
import AddRequestNewCode from '../../add-mfa/sms/request-new-code/page'
import UpdateCheckYourPhone from '../../update-sms-mfa/check-your-phone/page'
import UpdateEnterPhoneNumber from '../../update-sms-mfa/enter-phone-number/page'
import UpdateSmsMfa from '../../update-sms-mfa/page'
import UpdateRequestNewCode from '../../update-sms-mfa/request-new-code/page'

import { smsMfaFlowPaths } from './flows'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))
vi.mock('@/lib/auth/step-up/stepUpToken', () => ({ requireStepUp: vi.fn() }))
vi.mock('./EnterPhoneNumberForm', () => ({
  EnterPhoneNumberForm: ({ flow }: { flow: string }) => <p>Enter phone number: {flow}</p>,
}))
vi.mock('./CheckYourPhoneForm', () => ({
  CheckYourPhoneForm: ({ flow }: { flow: string }) => <p>Check your phone: {flow}</p>,
}))
vi.mock('./RequestNewCodeForm', () => ({
  RequestNewCodeForm: ({ flow }: { flow: string }) => <p>Request new code: {flow}</p>,
}))

describe.each([
  ['update', UpdateSmsMfa],
  ['add', AddSmsMfa],
] as const)('the %s flow root', (flow, Page) => {
  it('requires step-up, then starts at the phone number', async () => {
    await expect(Page()).rejects.toThrow()

    expect(requireStepUp).toHaveBeenCalledExactlyOnceWith({
      returnTo: smsMfaFlowPaths[flow].root,
    })
    expect(redirect).toHaveBeenCalledExactlyOnceWith(smsMfaFlowPaths[flow].enterPhoneNumber)
  })
})

describe.each([
  ['update', UpdateEnterPhoneNumber],
  ['add', AddEnterPhoneNumber],
] as const)('the %s flow phone number step', (flow, Page) => {
  it('requires step-up scoped to the flow root', async () => {
    render(await Page())

    expect(requireStepUp).toHaveBeenCalledExactlyOnceWith({
      returnTo: smsMfaFlowPaths[flow].root,
    })
    expect(screen.getByText(`Enter phone number: ${flow}`)).toBeVisible()
  })

  it('renders nothing without step-up', async () => {
    const redirected = new Error('redirected')
    vi.mocked(requireStepUp).mockRejectedValueOnce(redirected)

    await expect(Page()).rejects.toThrow(redirected)
  })
})

// Sending the code used up the token, so later steps do not need it.
describe.each([
  ['update', 'Check your phone', UpdateCheckYourPhone],
  ['update', 'Request new code', UpdateRequestNewCode],
  ['add', 'Check your phone', AddCheckYourPhone],
  ['add', 'Request new code', AddRequestNewCode],
] as const)('the %s flow step "%s"', (flow, step, Page) => {
  it('does not require step-up', () => {
    render(Page())

    expect(requireStepUp).not.toHaveBeenCalled()
    expect(screen.getByText(`${step}: ${flow}`)).toBeVisible()
  })
})
