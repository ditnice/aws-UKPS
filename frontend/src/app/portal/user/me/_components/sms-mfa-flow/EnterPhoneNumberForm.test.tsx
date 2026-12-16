import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { buildSignInHref } from '@/lib/auth/routing'
import { refreshSession } from '@/lib/auth/sessionRefresh'
import { errorMessages } from '@/lib/form/errorMessages'
import { router } from '@/test-utils/nextNavigation'

import { buildMyDetailsHref } from '../../navigation'

import { EnterPhoneNumberForm } from './EnterPhoneNumberForm'
import { smsMfaFlowPaths } from './flows'
import { startSmsMfaUpdateAction } from './startSmsMfaUpdateAction'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))
vi.mock('@/lib/auth/sessionRefresh', () => ({ refreshSession: vi.fn() }))
vi.mock('./startSmsMfaUpdateAction', () => ({ startSmsMfaUpdateAction: vi.fn() }))

const validPhoneNumber = '07123212321'
const copy = {
  heading: 'Form heading',
  intro: 'Intro copy',
  submitErrorFallback: 'Fallback error',
}

let user: ReturnType<typeof userEvent.setup>

const getInput = () => screen.getByLabelText(/Phone number/i)
const submit = async (phoneNumber?: string) => {
  if (phoneNumber) {
    await user.clear(getInput())
    await user.type(getInput(), phoneNumber)
  }
  await user.click(screen.getByRole('button', { name: 'Continue' }))
}

beforeEach(() => {
  user = userEvent.setup()
  vi.mocked(refreshSession).mockResolvedValue('renewed')
  vi.mocked(startSmsMfaUpdateAction).mockResolvedValue({ status: 'error' })
  render(<EnterPhoneNumberForm flow="add" copy={copy} />)
})

describe('EnterPhoneNumberForm', () => {
  it('renders the form with the flow-specific copy', () => {
    expect(screen.getByRole('heading', { name: copy.heading, level: 1 })).toBeVisible()
    expect(screen.getByText(copy.intro)).toBeVisible()
    expect(screen.getByRole('link', { name: 'Back' })).toHaveAttribute('href', buildMyDetailsHref())
    expect(getInput()).toHaveValue('')
    expect(getInput()).toHaveAttribute('type', 'tel')
    expect(getInput()).toHaveAttribute('autocomplete', 'tel')
    expect(screen.getByText('For international numbers include a country code.')).toBeVisible()
    expect(startSmsMfaUpdateAction).not.toHaveBeenCalled()
  })

  it.each([undefined, '   '])('requires a phone number (%j)', async (phoneNumber) => {
    await submit(phoneNumber)

    expect(await screen.findByText(errorMessages.personalPhoneRequired)).toBeVisible()
    expect(startSmsMfaUpdateAction).not.toHaveBeenCalled()
  })

  it.each(['123', 'abcdefghijk', '07700', '+999123456789'])(
    'rejects the invalid phone number %s',
    async (phoneNumber) => {
      await submit(phoneNumber)

      expect(await screen.findByText(errorMessages.phoneFormat)).toBeVisible()
      expect(startSmsMfaUpdateAction).not.toHaveBeenCalled()
    },
  )

  it('only validates on submit', async () => {
    await user.type(getInput(), '123')
    await user.tab()
    expect(screen.queryByText(errorMessages.phoneFormat)).not.toBeInTheDocument()

    await submit()
    expect(await screen.findByText(errorMessages.phoneFormat)).toBeVisible()

    await submit(validPhoneNumber)
    expect(startSmsMfaUpdateAction).toHaveBeenCalledOnce()
  })

  it.each([
    [validPhoneNumber, validPhoneNumber],
    ['+447532123432', '+447532123432'],
    [`  ${validPhoneNumber}  `, validPhoneNumber],
  ])('renews the session, then submits %j', async (entered, phoneNumber) => {
    await submit(entered)

    expect(startSmsMfaUpdateAction).toHaveBeenCalledExactlyOnceWith({ flow: 'add', phoneNumber })
    expect(refreshSession).toHaveBeenCalledBefore(vi.mocked(startSmsMfaUpdateAction))
  })

  it('goes to sign in without submitting when the session has ended', async () => {
    vi.mocked(refreshSession).mockResolvedValue('expired')

    await submit(validPhoneNumber)

    expect(router.replace).toHaveBeenCalledExactlyOnceWith(
      buildSignInHref(smsMfaFlowPaths.add.enterPhoneNumber),
    )
    expect(startSmsMfaUpdateAction).not.toHaveBeenCalled()
  })

  it.each(['csrfFailed', 'unavailable'] as const)(
    'shows an error without submitting when renewal is %s',
    async (outcome) => {
      vi.mocked(refreshSession).mockResolvedValue(outcome)

      await submit(validPhoneNumber)

      expect(await screen.findByText(copy.submitErrorFallback)).toBeVisible()
      expect(startSmsMfaUpdateAction).not.toHaveBeenCalled()
    },
  )

  it.each([
    ['invalidPhoneNumber', errorMessages.phoneFormat],
    ['tooManyRequests', errorMessages.tooManySecurityCodeRequests],
    ['error', copy.submitErrorFallback],
  ] as const)('shows the error for %s and keeps the number', async (status, message) => {
    vi.mocked(startSmsMfaUpdateAction).mockResolvedValue({ status })

    await submit(validPhoneNumber)

    expect(await screen.findByText(message)).toBeVisible()
    expect(getInput()).toHaveValue(validPhoneNumber)
  })

  it('can be resubmitted after the action throws', async () => {
    vi.mocked(startSmsMfaUpdateAction).mockRejectedValue(new Error('network'))

    await submit(validPhoneNumber)
    expect(await screen.findByText(copy.submitErrorFallback)).toBeVisible()
    await submit()

    expect(startSmsMfaUpdateAction).toHaveBeenCalledTimes(2)
  })
})
