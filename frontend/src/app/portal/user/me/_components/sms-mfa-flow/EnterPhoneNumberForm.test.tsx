import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { EnterPhoneNumberForm } from './EnterPhoneNumberForm'

const { pushMock, initiateMock, buildMyDetailsHrefMock } = vi.hoisted(() => ({
  pushMock: vi.fn(),
  initiateMock: vi.fn(),
  buildMyDetailsHrefMock: vi.fn(),
}))

vi.mock('next/navigation', () => ({
  useRouter: () => ({ push: pushMock }),
}))

vi.mock('@/client/generated/sdk.gen', () => ({
  initiateUpdateSmsMultiFactorAuthentication: initiateMock,
}))

vi.mock('../../navigation', () => ({
  buildMyDetailsHref: buildMyDetailsHrefMock,
}))

vi.mock('@/components/PageHeader/PageHeader', () => ({
  PageHeader: ({ heading, backLink }: { heading: string; backLink: React.ReactNode }) => (
    <header>
      <h1>{heading}</h1>
      {backLink}
    </header>
  ),
}))

vi.mock('@/components/BackLink/BackLink', () => ({
  BackLink: ({ href, children }: { href: string; children?: React.ReactNode }) => (
    <a href={href}>{children ?? 'Back'}</a>
  ),
}))

vi.mock('@/components/Placeholder/ErrorState', () => ({
  ErrorState: ({ children }: { children: React.ReactNode }) => <div role="alert">{children}</div>,
}))

const storage = {
  useStore: vi.fn(),
  set: vi.fn(),
  clear: vi.fn(),
  getSnapshot: vi.fn(),
}

const paths = {
  enterPhoneNumber: '/enter',
  checkYourPhone: '/check',
  requestNewCode: '/request-new',
}

const copy = {
  heading: 'Enter your phone number',
  intro: 'Intro copy',
  submitErrorFallback: 'Fallback error',
}

describe('EnterPhoneNumberForm', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    buildMyDetailsHrefMock.mockReturnValue('/my-details')
  })

  it('renders flow-specific copy and submits a valid phone number', async () => {
    initiateMock.mockResolvedValue({ data: {}, error: undefined, response: { status: 200 } })
    const user = userEvent.setup()

    render(<EnterPhoneNumberForm storage={storage as never} paths={paths} copy={copy} />)

    expect(screen.getByRole('heading', { name: 'Enter your phone number' })).toBeInTheDocument()
    expect(screen.getByText('Intro copy')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Back' })).toHaveAttribute('href', '/my-details')

    await user.type(screen.getByLabelText(/Phone number/i), '07123456789')
    await user.click(screen.getByRole('button', { name: 'Continue' }))

    await waitFor(() => {
      expect(initiateMock).toHaveBeenCalledWith({
        body: { phoneNumber: '07123456789' },
        credentials: 'include',
      })
    })
    expect(storage.set).toHaveBeenCalledWith({ phoneNumber: '07123456789' })
    expect(pushMock).toHaveBeenCalledWith('/check')
  })

  it('maps 400 errors to the phone number field', async () => {
    initiateMock.mockResolvedValue({
      data: undefined,
      error: { detail: 'Bad request' },
      response: { status: 400 },
    })
    const user = userEvent.setup()

    render(<EnterPhoneNumberForm storage={storage as never} paths={paths} copy={copy} />)

    await user.type(screen.getByLabelText(/Phone number/i), '07123456789')
    await user.click(screen.getByRole('button', { name: 'Continue' }))

    await waitFor(() => {
      expect(
        screen.getByText(
          'Enter a phone number, like 01632 960 001, 07700 900 982 or +44 808 157 0192',
        ),
      ).toBeInTheDocument()
    })
    expect(storage.set).not.toHaveBeenCalled()
    expect(pushMock).not.toHaveBeenCalled()
  })

  it('shows flow-specific fallback for unexpected errors', async () => {
    initiateMock.mockRejectedValue(new Error('network'))
    const user = userEvent.setup()

    render(<EnterPhoneNumberForm storage={storage as never} paths={paths} copy={copy} />)

    await user.type(screen.getByLabelText(/Phone number/i), '07123456789')
    await user.click(screen.getByRole('button', { name: 'Continue' }))

    await waitFor(() => {
      expect(screen.getByRole('alert')).toHaveTextContent('Fallback error')
    })
  })
})
