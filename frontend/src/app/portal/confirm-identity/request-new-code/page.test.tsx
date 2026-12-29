import { act, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { startReauthentication, type ReauthenticationChallengeDto } from '@/client/generated'
import { fakeReauthenticationChallengeDto } from '@/client/generated/@faker-js/faker.gen'
import { errorMessages } from '@/lib/form/errorMessages'
import { notFoundError, redirect, router } from '@/test-utils/nextNavigation'

import { confirmIdentityAction } from '../confirmIdentityAction'
import { ConfirmIdentityProvider } from '../ConfirmIdentityContext'
import { ConfirmIdentityForm } from '../ConfirmIdentityForm'
import { getConfirmIdentityPageHref } from '../navigation'

import ConfirmIdentityRequestNewCodePage from './page'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))
vi.mock('../confirmIdentityAction', () => ({ confirmIdentityAction: vi.fn() }))
vi.mock('@/client/generated', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/client/generated')>()),
  startReauthentication: vi.fn(),
}))

type StartResult = Awaited<ReturnType<typeof startReauthentication>>

const returnTo = '/portal/protected'
const challenge: ReauthenticationChallengeDto = {
  ...fakeReauthenticationChallengeDto(),
  challengeType: 'SmsMultiFactorAuthenticationRequired',
  alternativeMfaMethods: [],
}

const mockStart = (authenticationSession: string) =>
  vi.mocked(startReauthentication).mockResolvedValue({
    data: { ...challenge, authenticationSession },
  } as StartResult)

const getPage = (params: { returnTo?: string } = { returnTo }) =>
  ConfirmIdentityRequestNewCodePage({ searchParams: Promise.resolve(params) })

let user: ReturnType<typeof userEvent.setup>

const clickButton = (name: string) => user.click(screen.getByRole('button', { name }))
const submitCode = async () => {
  const input = await screen.findByLabelText('Security code')
  await user.clear(input)
  await user.type(input, '123456')
  await clickButton('Continue')
}

// The provider is in the layout, so it outlives moving between the two pages.
const renderCodeStep = async () => {
  const { rerender } = render(<ConfirmIdentityForm returnTo={returnTo} />, {
    wrapper: ConfirmIdentityProvider,
  })
  await user.type(screen.getByLabelText('Password'), 'secret')
  await clickButton('Continue')
  await screen.findByLabelText('Security code')

  return {
    showRequestPage: async () => rerender(await getPage()),
    showConfirmPage: () => rerender(<ConfirmIdentityForm returnTo={returnTo} />),
  }
}

beforeEach(() => {
  user = userEvent.setup()
  mockStart('first-session')
  vi.mocked(confirmIdentityAction).mockResolvedValue({ status: 'invalidCode' })
})

describe('ConfirmIdentityRequestNewCodePage', () => {
  it('only sends a new code when asked, then returns to enter it', async () => {
    const { showRequestPage, showConfirmPage } = await renderCodeStep()
    await showRequestPage()
    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent(
      'Request a new security code',
    )
    expect(startReauthentication).toHaveBeenCalledOnce()
    expect(screen.getByRole('link', { name: 'Back' })).toHaveAttribute(
      'href',
      getConfirmIdentityPageHref({ returnTo }),
    )
    mockStart('second-session')

    await clickButton('Request a new code')

    expect(startReauthentication).toHaveBeenLastCalledWith({
      body: { password: 'secret', preference: 'Sms' },
      credentials: 'include',
    })
    expect(router.replace).toHaveBeenCalledExactlyOnceWith(getConfirmIdentityPageHref({ returnTo }))

    showConfirmPage()
    await submitCode()
    expect(confirmIdentityAction).toHaveBeenCalledExactlyOnceWith(
      expect.objectContaining({ authenticationSession: 'second-session' }),
    )
  })

  it('does not navigate when a new code arrives after leaving', async () => {
    const { showRequestPage, showConfirmPage } = await renderCodeStep()
    await showRequestPage()
    let resolve: (result: StartResult) => void = () => {}
    const promise = new Promise<StartResult>((res) => {
      resolve = res
    })
    vi.mocked(startReauthentication).mockReturnValue(
      promise as ReturnType<typeof startReauthentication>,
    )
    await clickButton('Request a new code')
    showConfirmPage()

    await act(async () => {
      resolve({ data: challenge } as StartResult)
      await promise
    })

    expect(router.replace).not.toHaveBeenCalled()
  })

  it('keeps counting invalid codes when going back without a new code', async () => {
    const { showRequestPage, showConfirmPage } = await renderCodeStep()
    await submitCode()
    await submitCode()
    await showRequestPage()
    showConfirmPage()

    await submitCode()

    expect(await screen.findByText(errorMessages.tooManyInvalidMfaCodes)).toBeVisible()
  })

  it.each([
    [400, errorMessages.incorrectPassword],
    [429, errorMessages.tooManyIdentityAttempts],
    [500, errorMessages.mfaCodeRequestFailed],
  ])('shows an error for a %s response', async (status, message) => {
    const { showRequestPage } = await renderCodeStep()
    await showRequestPage()
    vi.mocked(startReauthentication).mockResolvedValue({
      error: {},
      response: new Response(null, { status }),
    } as StartResult)

    await clickButton('Request a new code')

    expect(await screen.findByText(message)).toBeVisible()
    expect(screen.getByRole('button', { name: 'Request a new code' })).toBeEnabled()
    expect(router.replace).not.toHaveBeenCalled()
  })

  it('returns to the password when it is no longer in memory', async () => {
    const page = await getPage()

    expect(() => render(page, { wrapper: ConfirmIdentityProvider })).toThrow()
    expect(redirect).toHaveBeenCalledWith(getConfirmIdentityPageHref({ returnTo }), 'replace')
  })

  it('throws not found without a valid returnTo', async () => {
    await expect(getPage({})).rejects.toThrow(notFoundError)
  })
})
