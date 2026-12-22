import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { errorMessages } from '@/lib/form/errorMessages'
import { router } from '@/test-utils/nextNavigation'
import { fillInput } from '@/test-utils/userInteractions'

import { registrationAnswersStorageKey } from '../../_lib/registrationAnswers'

import { HeadOfficeContactDetailsForm } from './HeadOfficeContactDetailsForm'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

const continueHref = '/register-organisation/signing-authority'

let user: ReturnType<typeof userEvent.setup>

beforeEach(() => {
  user = userEvent.setup()
})

afterEach(() => {
  sessionStorage.clear()
  window.location.hash = ''
})

const savedAnswers = () => JSON.parse(sessionStorage.getItem(registrationAnswersStorageKey) ?? '{}')

const getEmailInput = () => screen.getByRole('textbox', { name: 'Head office email address' })
const getPhoneInput = () => screen.getByRole('textbox', { name: 'Head office phone number' })

const continueWith = async (email: string, phone: string) => {
  await fillInput(user, getEmailInput(), email)
  await fillInput(user, getPhoneInput(), phone)
  await user.click(screen.getByRole('button', { name: 'Continue' }))
}

describe('HeadOfficeContactDetailsForm', () => {
  it('shows the email and phone fields, with a hint only on the phone number', () => {
    render(<HeadOfficeContactDetailsForm continueHref={continueHref} />)

    expect(getEmailInput()).toHaveValue('')
    expect(getEmailInput()).not.toHaveAccessibleDescription()
    expect(getPhoneInput()).toHaveValue('')
    expect(getPhoneInput()).toHaveAccessibleDescription(
      'For international numbers include the country code.',
    )
  })

  it('moves to the field a check your answers Change link names', () => {
    window.location.hash = '#headOfficePhone'

    render(<HeadOfficeContactDetailsForm continueHref={continueHref} />)

    expect(getPhoneInput()).toHaveFocus()
  })

  it('shows an error for each empty field', async () => {
    render(<HeadOfficeContactDetailsForm continueHref={continueHref} />)

    await continueWith(' ', ' ')

    expect(getEmailInput()).toHaveAccessibleDescription(
      `Error: ${errorMessages.organisationEmailRequired}`,
    )
    expect(getPhoneInput()).toHaveAccessibleDescription(
      expect.stringContaining(`Error: ${errorMessages.phoneNumberRequired}`),
    )
    expect(router.push).not.toHaveBeenCalled()
    expect(sessionStorage.getItem(registrationAnswersStorageKey)).toBeNull()
  })

  it('shows an error for each field in the wrong format', async () => {
    render(<HeadOfficeContactDetailsForm continueHref={continueHref} />)

    await continueWith('name@', '0123')

    expect(screen.getByText(errorMessages.emailFormat)).toBeInTheDocument()
    expect(screen.getByText(errorMessages.phoneFormat)).toBeInTheDocument()
    expect(router.push).not.toHaveBeenCalled()
  })

  it('does not check the fields before the first continue', async () => {
    render(<HeadOfficeContactDetailsForm continueHref={continueHref} />)

    await user.type(getEmailInput(), 'name@')
    await user.tab()

    expect(screen.queryByText(errorMessages.emailFormat)).not.toBeInTheDocument()
  })

  it('rechecks each field when the user leaves it after a failed continue', async () => {
    render(<HeadOfficeContactDetailsForm continueHref={continueHref} />)

    await continueWith('name@', '0123')
    await fillInput(user, getEmailInput(), 'office@example.com')
    await user.tab()

    expect(screen.queryByText(errorMessages.emailFormat)).not.toBeInTheDocument()
    expect(screen.getByText(errorMessages.phoneFormat)).toBeInTheDocument()
  })

  it('saves the contact details alongside earlier answers and continues', async () => {
    sessionStorage.setItem(
      registrationAnswersStorageKey,
      JSON.stringify({ organisationName: 'Acme Ltd' }),
    )
    render(<HeadOfficeContactDetailsForm continueHref={continueHref} />)

    await continueWith(' office@example.com ', '+44 808 157 0192')

    expect(router.push).toHaveBeenCalledWith('/register-organisation/signing-authority')
    expect(savedAnswers()).toEqual({
      organisationName: 'Acme Ltd',
      headOfficeEmail: 'office@example.com',
      headOfficePhone: '+44 808 157 0192',
    })
  })

  it('shows the saved answers', () => {
    sessionStorage.setItem(
      registrationAnswersStorageKey,
      JSON.stringify({ headOfficeEmail: 'office@example.com', headOfficePhone: '01632 960 001' }),
    )
    render(<HeadOfficeContactDetailsForm continueHref={continueHref} />)

    expect(getEmailInput()).toHaveValue('office@example.com')
    expect(getPhoneInput()).toHaveValue('01632 960 001')
  })
})
