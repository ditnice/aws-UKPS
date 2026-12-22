import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { errorMessages } from '@/lib/form/errorMessages'
import { router } from '@/test-utils/nextNavigation'
import { fillInput } from '@/test-utils/userInteractions'

import { registrationAnswersStorageKey } from '../../_lib/registrationAnswers'

import { YourDetailsForm } from './YourDetailsForm'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

const continueHref = '/register-organisation/check-your-answers'

let user: ReturnType<typeof userEvent.setup>

beforeEach(() => {
  user = userEvent.setup()
})

afterEach(() => {
  sessionStorage.clear()
  window.location.hash = ''
})

const savedAnswers = () => JSON.parse(sessionStorage.getItem(registrationAnswersStorageKey) ?? '{}')

const getNameInput = () => screen.getByRole('textbox', { name: 'Full name' })
const getEmailInput = () => screen.getByRole('textbox', { name: 'Email address' })
const getPhoneInput = () => screen.getByRole('textbox', { name: 'Phone number' })

const validDetails = {
  name: 'Jo Bloggs',
  email: 'jo.bloggs@example.com',
  phone: '07845 796 824',
}

const continueWith = async (details: Partial<typeof validDetails>) => {
  const { name, email, phone } = { ...validDetails, ...details }
  await fillInput(user, getNameInput(), name)
  await fillInput(user, getEmailInput(), email)
  await fillInput(user, getPhoneInput(), phone)
  await user.click(screen.getByRole('button', { name: 'Continue' }))
}

describe('YourDetailsForm', () => {
  it('shows the empty fields, named for autofill, with their hints', () => {
    render(<YourDetailsForm continueHref={continueHref} />)

    expect(getNameInput()).toHaveValue('')
    expect(getNameInput()).toHaveAttribute('name', 'name')
    expect(getEmailInput()).toHaveValue('')
    expect(getEmailInput()).toHaveAttribute('name', 'email')
    expect(getEmailInput()).toHaveAccessibleDescription(
      'This must be a monitored email, as the account setup link will be sent here.',
    )
    expect(getPhoneInput()).toHaveValue('')
    expect(getPhoneInput()).toHaveAttribute('name', 'tel')
    expect(getPhoneInput()).toHaveAccessibleDescription(
      'This number will be visible to horizon scanning organisations. For international numbers include the country code.',
    )
  })

  it('moves to the field a check your answers Change link names', () => {
    window.location.hash = '#championEmail'

    render(<YourDetailsForm continueHref={continueHref} />)

    expect(getEmailInput()).toHaveFocus()
  })

  it.each([
    [{ name: ' ' }, errorMessages.personalFullNameRequired],
    [{ email: ' ' }, errorMessages.organisationEmailRequired],
    [{ email: 'name@' }, errorMessages.emailFormat],
    [{ phone: ' ' }, errorMessages.personalPhoneRequired],
    [{ phone: '0123' }, errorMessages.phoneFormat],
  ])('shows an error when continuing with %j', async (details, message) => {
    render(<YourDetailsForm continueHref={continueHref} />)

    await continueWith(details)

    expect(screen.getByText(message)).toBeInTheDocument()
    expect(router.push).not.toHaveBeenCalled()
    expect(sessionStorage.getItem(registrationAnswersStorageKey)).toBeNull()
  })

  it('rechecks a field when the user leaves it after a failed continue', async () => {
    render(<YourDetailsForm continueHref={continueHref} />)

    await continueWith({ email: 'name@' })
    await fillInput(user, getEmailInput(), 'name@example.com')
    await user.tab()

    expect(screen.queryByText(errorMessages.emailFormat)).not.toBeInTheDocument()
  })

  it('saves the details alongside earlier answers and continues to check your answers', async () => {
    sessionStorage.setItem(
      registrationAnswersStorageKey,
      JSON.stringify({ organisationName: 'Acme Ltd' }),
    )
    render(<YourDetailsForm continueHref={continueHref} />)

    await continueWith({
      name: ' Jo Bloggs ',
      email: ' jo.bloggs@example.com ',
      phone: ' 07845 796 824 ',
    })

    expect(router.push).toHaveBeenCalledWith('/register-organisation/check-your-answers')
    expect(savedAnswers()).toEqual({
      organisationName: 'Acme Ltd',
      championFullName: 'Jo Bloggs',
      championEmail: 'jo.bloggs@example.com',
      championPhone: '07845 796 824',
    })
  })

  it('shows the saved answers', () => {
    sessionStorage.setItem(
      registrationAnswersStorageKey,
      JSON.stringify({
        championFullName: 'Jo Bloggs',
        championEmail: 'jo.bloggs@example.com',
        championPhone: '07845 796 824',
      }),
    )
    render(<YourDetailsForm continueHref={continueHref} />)

    expect(getNameInput()).toHaveValue('Jo Bloggs')
    expect(getEmailInput()).toHaveValue('jo.bloggs@example.com')
    expect(getPhoneInput()).toHaveValue('07845 796 824')
  })
})
