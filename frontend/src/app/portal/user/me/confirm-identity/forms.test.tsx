import { initialFormState } from '@tanstack/react-form-nextjs'
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useActionState } from 'react'
import { renderToString } from 'react-dom/server'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import CodeForm from './CodeForm'
import { completeReauthenticationAction } from './completeReauthenticationAction'
import PasswordForm from './PasswordForm'
import { startReauthenticationAction } from './startReauthenticationAction'

vi.mock('./startReauthenticationAction', () => ({ startReauthenticationAction: vi.fn() }))
vi.mock('./completeReauthenticationAction', () => ({ completeReauthenticationAction: vi.fn() }))

vi.mock('react', async (importOriginal) => ({
  ...(await importOriginal<typeof import('react')>()),
  useActionState: vi.fn(),
}))

const mockAction = vi.fn()
const mockActionState = (state: Record<string, unknown> = {}) =>
  vi
    .mocked(useActionState)
    .mockReturnValue([{ ...initialFormState, ...state }, mockAction, false] as never)

const cases = [
  {
    name: 'PasswordForm',
    action: startReauthenticationAction,
    field: 'password',
    label: /^password$/i,
    validValue: 'secret',
    render: () => <PasswordForm returnTo="/portal/x" />,
  },
  {
    name: 'CodeForm',
    action: completeReauthenticationAction,
    field: 'code',
    label: /security code/i,
    validValue: '123456',
    render: () => <CodeForm label="Security code" returnTo="/portal/x" />,
  },
]

describe.each(cases)('$name', ({ action, field, label, validValue, render: ui }) => {
  beforeEach(() => {
    vi.clearAllMocks()
    mockActionState()
  })

  it('uses its server action with the initial form state', () => {
    render(ui())

    expect(useActionState).toHaveBeenCalledWith(action, initialFormState)
  })

  it('posts returnTo with the form, so it works without JavaScript', () => {
    const { container } = render(ui())

    const form = container.querySelector('form')!
    expect(form.querySelector('input[type="hidden"][name="returnTo"]')).toHaveValue('/portal/x')
    expect(screen.getByLabelText(label)).toHaveAttribute('name', field)
    expect(form).toContainElement(screen.getByRole('button', { name: 'Continue' }))
  })

  it('renders server errors into the HTML, for when JavaScript is off', () => {
    mockActionState({
      errorMap: { onServer: { fields: { [field]: ['Server says no'] } } },
      errors: ['Form-level problem'],
    })

    const html = renderToString(ui())

    expect(html).toContain('Server says no')
    expect(html).toContain('Form-level problem')
  })

  it('submits the form data to the action when valid', async () => {
    const user = userEvent.setup()
    render(ui())

    await user.type(screen.getByLabelText(label), validValue)
    await user.click(screen.getByRole('button', { name: 'Continue' }))

    expect(mockAction).toHaveBeenCalledTimes(1)
    const formData = mockAction.mock.calls[0][0] as FormData
    expect(formData.get(field)).toBe(validValue)
    expect(formData.get('returnTo')).toBe('/portal/x')
  })

  it('does not submit when the field is empty', async () => {
    const user = userEvent.setup()
    render(ui())

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    expect(mockAction).not.toHaveBeenCalled()
  })
})
