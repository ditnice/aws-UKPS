import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { errorMessages } from '@/lib/form/errorMessages'
import { router } from '@/test-utils/nextNavigation'
import { fillInput } from '@/test-utils/userInteractions'

import { registrationAnswersStorageKey } from '../../_lib/registrationAnswers'

import { SigningAuthorityForm } from './SigningAuthorityForm'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

const continueHref = '/register-organisation/your-details'

let user: ReturnType<typeof userEvent.setup>

beforeEach(() => {
  user = userEvent.setup()
})

afterEach(() => {
  sessionStorage.clear()
  window.location.hash = ''
})

const savedAnswers = () => JSON.parse(sessionStorage.getItem(registrationAnswersStorageKey) ?? '{}')

const getNameInput = () => screen.getByRole('textbox', { name: 'Full name of signing authority' })
const getRoleInput = () =>
  screen.getByRole('textbox', { name: 'Role of signing authority within the company' })
const getEmailInput = () =>
  screen.getByRole('textbox', { name: 'Email address of signing authority' })

const continueWith = async (name: string, role: string, email: string) => {
  await fillInput(user, getNameInput(), name)
  await fillInput(user, getRoleInput(), role)
  await fillInput(user, getEmailInput(), email)
  await user.click(screen.getByRole('button', { name: 'Continue' }))
}

describe('SigningAuthorityForm', () => {
  it('shows the three empty fields, with a hint only on the email address', () => {
    render(<SigningAuthorityForm continueHref={continueHref} />)

    expect(getNameInput()).toHaveValue('')
    expect(getNameInput()).not.toHaveAccessibleDescription()
    expect(getRoleInput()).toHaveValue('')
    expect(getRoleInput()).not.toHaveAccessibleDescription()
    expect(getEmailInput()).toHaveValue('')
    expect(getEmailInput()).toHaveAccessibleDescription(
      'This must be a monitored email, as the agreement will be sent here for digital signing.',
    )
  })

  it('moves to the field a check your answers Change link names', () => {
    window.location.hash = '#signingAuthorityRole'

    render(<SigningAuthorityForm continueHref={continueHref} />)

    expect(getRoleInput()).toHaveFocus()
  })

  it('shows an error for each empty field', async () => {
    render(<SigningAuthorityForm continueHref={continueHref} />)

    await continueWith(' ', ' ', ' ')

    expect(screen.getByText(errorMessages.signingAuthorityNameRequired)).toBeInTheDocument()
    expect(screen.getByText(errorMessages.signingAuthorityRoleRequired)).toBeInTheDocument()
    expect(screen.getByText(errorMessages.organisationEmailRequired)).toBeInTheDocument()
    expect(router.push).not.toHaveBeenCalled()
    expect(sessionStorage.getItem(registrationAnswersStorageKey)).toBeNull()
  })

  it('shows an error for an email address in the wrong format', async () => {
    render(<SigningAuthorityForm continueHref={continueHref} />)

    await continueWith('Jane Smith', 'Director', 'jane@')

    expect(screen.getByText(errorMessages.emailFormat)).toBeInTheDocument()
    expect(router.push).not.toHaveBeenCalled()
  })

  it('rechecks each field when the user leaves it after a failed continue', async () => {
    render(<SigningAuthorityForm continueHref={continueHref} />)

    await continueWith('', '', '')
    await user.type(getNameInput(), 'Jane Smith')
    await user.tab()

    expect(screen.queryByText(errorMessages.signingAuthorityNameRequired)).not.toBeInTheDocument()
    expect(screen.getByText(errorMessages.signingAuthorityRoleRequired)).toBeInTheDocument()
  })

  it('saves the signing authority alongside earlier answers and continues', async () => {
    sessionStorage.setItem(
      registrationAnswersStorageKey,
      JSON.stringify({ organisationName: 'Acme Ltd' }),
    )
    render(<SigningAuthorityForm continueHref={continueHref} />)

    await continueWith(' Jane Smith ', ' Director ', ' jane.smith@example.com ')

    expect(router.push).toHaveBeenCalledWith('/register-organisation/your-details')
    expect(savedAnswers()).toEqual({
      organisationName: 'Acme Ltd',
      signingAuthorityName: 'Jane Smith',
      signingAuthorityRole: 'Director',
      signingAuthorityEmail: 'jane.smith@example.com',
    })
  })

  it('shows the saved answers', () => {
    sessionStorage.setItem(
      registrationAnswersStorageKey,
      JSON.stringify({
        signingAuthorityName: 'Jane Smith',
        signingAuthorityRole: 'Director',
        signingAuthorityEmail: 'jane.smith@example.com',
      }),
    )
    render(<SigningAuthorityForm continueHref={continueHref} />)

    expect(getNameInput()).toHaveValue('Jane Smith')
    expect(getRoleInput()).toHaveValue('Director')
    expect(getEmailInput()).toHaveValue('jane.smith@example.com')
  })
})
