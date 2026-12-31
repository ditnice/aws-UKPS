import { initialFormState } from '@tanstack/react-form-nextjs'
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useActionState } from 'react'
import { renderToString } from 'react-dom/server'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { errorMessages } from '@/lib/form/errorMessages'

import ResetMfaForm from './ResetMfaForm'

vi.mock('./resetMfaAction', () => ({ resetMfaAction: vi.fn() }))

// Keep the real React, but make useActionState controllable
vi.mock('react', async (importOriginal) => ({
  ...(await importOriginal<typeof import('react')>()),
  useActionState: vi.fn(),
}))

const token = 'test-token'
const passwordError = 'The password is incorrect'
const incorrectPasswordState = {
  errorMap: { onServer: { fields: { password: [passwordError] } } },
}

const mockAction = vi.fn()

const mockActionState = (state: object = {}) =>
  vi
    .mocked(useActionState)
    .mockReturnValue([{ ...initialFormState, ...state }, mockAction, false] as never)

const setup = () => ({ user: userEvent.setup(), ...render(<ResetMfaForm token={token} />) })

const getPassword = () => screen.getByLabelText('Password')
const getSubmit = () => screen.getByRole('button', { name: 'Reset multi-factor authentication' })

describe('ResetMfaForm', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    mockActionState()
  })

  it('submits the token with the password', async () => {
    const { user } = setup()

    await user.type(getPassword(), 'Passw0rd!')
    await user.click(getSubmit())

    await vi.waitFor(() => expect(mockAction).toHaveBeenCalledOnce())
    expect(Object.fromEntries(mockAction.mock.calls[0][0])).toEqual({
      token,
      password: 'Passw0rd!',
    })
  })

  it('asks for the password when it is empty', async () => {
    const { user } = setup()

    await user.click(getSubmit())

    expect(await screen.findByText(errorMessages.passwordRequired)).toBeInTheDocument()
    expect(mockAction).not.toHaveBeenCalled()
  })

  it('submits a password autofilled without firing an input event', async () => {
    const { user } = setup()

    // The native setter bypasses React's change tracking, as browser autofill can.
    Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value')?.set?.call(
      getPassword(),
      'Passw0rd!',
    )
    await user.click(getSubmit())

    await vi.waitFor(() => expect(mockAction).toHaveBeenCalledOnce())
    expect(Object.fromEntries(mockAction.mock.calls[0][0])).toEqual({
      token,
      password: 'Passw0rd!',
    })
    expect(screen.queryByText(errorMessages.passwordRequired)).not.toBeInTheDocument()
  })

  it('shows form-level errors', () => {
    mockActionState({ errors: [errorMessages.tooManyMfaResetAttempts] })

    setup()

    expect(screen.getByText(errorMessages.tooManyMfaResetAttempts)).toBeInTheDocument()
  })

  it('clears the password after a failed attempt', async () => {
    const { user, rerender } = setup()
    await user.type(getPassword(), 'wrong')

    mockActionState(incorrectPasswordState)
    rerender(<ResetMfaForm token={token} />)

    expect(await screen.findByText(passwordError)).toBeInTheDocument()
    expect(getPassword()).toHaveValue('')
  })

  it('can be submitted again after a server error', async () => {
    mockActionState(incorrectPasswordState)
    const { user } = setup()

    await user.type(getPassword(), 'Passw0rd!')
    expect(screen.queryByText(passwordError)).not.toBeInTheDocument()
    await user.click(getSubmit())

    await vi.waitFor(() => expect(mockAction).toHaveBeenCalledOnce())
  })

  it('renders the token and errors on the server, for when JavaScript is off', () => {
    mockActionState({ ...incorrectPasswordState, errors: [errorMessages.genericWithRetry] })

    const html = renderToString(<ResetMfaForm token={token} />)

    expect(html).toContain(`value="${token}"`)
    expect(html).toContain(passwordError)
    expect(html).toContain(errorMessages.genericWithRetry)
  })
})
