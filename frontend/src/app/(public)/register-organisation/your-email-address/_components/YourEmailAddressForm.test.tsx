import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { errorMessages } from '@/lib/form/errorMessages'
import { router } from '@/test-utils/nextNavigation'
import { fillInput } from '@/test-utils/userInteractions'

import { registrationAnswersStorageKey } from '../../_lib/registrationAnswers'

import { YourEmailAddressForm } from './YourEmailAddressForm'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

const continueHref = '/register-organisation/check-your-answers'

let user: ReturnType<typeof userEvent.setup>

beforeEach(() => {
  user = userEvent.setup()
})

afterEach(() => {
  sessionStorage.clear()
})

const savedAnswers = () => JSON.parse(sessionStorage.getItem(registrationAnswersStorageKey) ?? '{}')

const getEmailInput = () => screen.getByRole('textbox', { name: 'Email address' })

const continueWith = async (email: string) => {
  await fillInput(user, getEmailInput(), email)
  await user.click(screen.getByRole('button', { name: 'Continue' }))
}

describe('YourEmailAddressForm', () => {
  it('shows the empty email field with its hint', () => {
    render(<YourEmailAddressForm continueHref={continueHref} />)

    expect(getEmailInput()).toHaveValue('')
    expect(getEmailInput()).toHaveAttribute('name', 'email')
    expect(getEmailInput()).toHaveAccessibleDescription(
      'This must be a monitored email, as the account setup link will be sent here.',
    )
  })

  it.each([
    [' ', errorMessages.organisationEmailRequired],
    ['name@', errorMessages.emailFormat],
  ])('shows an error when continuing with %j', async (email, message) => {
    render(<YourEmailAddressForm continueHref={continueHref} />)

    await continueWith(email)

    expect(screen.getByText(message)).toBeInTheDocument()
    expect(router.push).not.toHaveBeenCalled()
    expect(sessionStorage.getItem(registrationAnswersStorageKey)).toBeNull()
  })

  it('rechecks the email when the user leaves the field after a failed continue', async () => {
    render(<YourEmailAddressForm continueHref={continueHref} />)

    await continueWith('name@')
    await fillInput(user, getEmailInput(), 'name@example.com')
    await user.tab()

    expect(screen.queryByText(errorMessages.emailFormat)).not.toBeInTheDocument()
  })

  it('saves the email alongside earlier answers and continues to check your answers', async () => {
    sessionStorage.setItem(
      registrationAnswersStorageKey,
      JSON.stringify({ organisationName: 'Acme Ltd' }),
    )
    render(<YourEmailAddressForm continueHref={continueHref} />)

    await continueWith(' jo.bloggs@example.com ')

    expect(router.push).toHaveBeenCalledWith('/register-organisation/check-your-answers')
    expect(savedAnswers()).toEqual({
      organisationName: 'Acme Ltd',
      championEmail: 'jo.bloggs@example.com',
    })
  })

  it('shows the saved answer', () => {
    sessionStorage.setItem(
      registrationAnswersStorageKey,
      JSON.stringify({ championEmail: 'jo.bloggs@example.com' }),
    )
    render(<YourEmailAddressForm continueHref={continueHref} />)

    expect(getEmailInput()).toHaveValue('jo.bloggs@example.com')
  })
})
