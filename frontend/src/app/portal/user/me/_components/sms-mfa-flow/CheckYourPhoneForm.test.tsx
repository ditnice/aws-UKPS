import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { CheckYourPhoneForm } from './CheckYourPhoneForm'

const { pushMock, verifyMock, buildMyDetailsHrefMock } = vi.hoisted(() => ({
  pushMock: vi.fn(),
  verifyMock: vi.fn(),
  buildMyDetailsHrefMock: vi.fn(),
}))

vi.mock('next/navigation', () => ({
  useRouter: () => ({ push: pushMock }),
}))

vi.mock('@/client/generated/sdk.gen', () => ({
  verifyUpdateSmsMultiFactorAuthentication: verifyMock,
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

describe('CheckYourPhoneForm', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    buildMyDetailsHrefMock.mockReturnValue('/my-details?mfaUpdated=secondary')
  })

  it('verifies code, clears storage, and redirects to manage details', async () => {
    verifyMock.mockResolvedValue({ data: {}, error: undefined, response: { status: 200 } })
    const user = userEvent.setup()

    render(<CheckYourPhoneForm storage={storage as never} paths={paths} />)

    expect(screen.getByRole('heading', { name: 'Check your phone' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Back' })).toHaveAttribute('href', '/enter')
    expect(screen.getByRole('link', { name: 'Not received text message?' })).toHaveAttribute(
      'href',
      '/request-new',
    )

    await user.type(screen.getByLabelText(/Enter the security code/i), '123456')
    await user.click(screen.getByRole('button', { name: 'Continue' }))

    await waitFor(() => {
      expect(verifyMock).toHaveBeenCalledWith({
        body: { code: '123456' },
        credentials: 'include',
      })
    })
    expect(storage.clear).toHaveBeenCalled()
    expect(buildMyDetailsHrefMock).toHaveBeenCalledWith({ mfaUpdated: 'secondary' })
    expect(pushMock).toHaveBeenCalledWith('/my-details?mfaUpdated=secondary')
  })

  it('maps 400 errors to incorrect code field error', async () => {
    verifyMock.mockResolvedValue({
      data: undefined,
      error: { detail: 'Bad request' },
      response: { status: 400 },
    })
    const user = userEvent.setup()

    render(<CheckYourPhoneForm storage={storage as never} paths={paths} />)

    await user.type(screen.getByLabelText(/Enter the security code/i), '123456')
    await user.click(screen.getByRole('button', { name: 'Continue' }))

    await waitFor(() => {
      expect(screen.getByText('The code is incorrect')).toBeInTheDocument()
    })
    expect(storage.clear).not.toHaveBeenCalled()
    expect(pushMock).not.toHaveBeenCalled()
  })
})
