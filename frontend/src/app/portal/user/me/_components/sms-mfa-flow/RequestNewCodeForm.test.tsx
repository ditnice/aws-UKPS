import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { RequestNewCodeForm } from './RequestNewCodeForm'

const { pushMock, initiateMock, resendMock } = vi.hoisted(() => ({
  pushMock: vi.fn(),
  initiateMock: vi.fn(),
  resendMock: vi.fn(),
}))

vi.mock('next/navigation', () => ({
  useRouter: () => ({ push: pushMock }),
}))

vi.mock('@/client/generated/sdk.gen', () => ({
  initiateUpdateSmsMultiFactorAuthentication: initiateMock,
  resendUpdateSmsMultiFactorAuthenticationCode: resendMock,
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

const paths = {
  enterPhoneNumber: '/enter',
  checkYourPhone: '/check',
  requestNewCode: '/request-new',
}

function makeStorage(phoneNumber = '07123456789') {
  return {
    useStore: vi.fn(() => ({
      status: 'ready',
      data: { phoneNumber },
      set: vi.fn(),
      clear: vi.fn(),
    })),
    set: vi.fn(),
    clear: vi.fn(),
    getSnapshot: vi.fn(),
  }
}

describe('RequestNewCodeForm', () => {
  beforeEach(() => {
    vi.clearAllMocks()
  })

  it('resends code when stored number is unchanged', async () => {
    resendMock.mockResolvedValue({ data: {}, error: undefined, response: { status: 200 } })
    const storage = makeStorage('07123456789')
    const user = userEvent.setup()

    render(<RequestNewCodeForm storage={storage as never} paths={paths} />)

    await user.click(screen.getByRole('button', { name: 'Request a new code' }))

    await waitFor(() => {
      expect(resendMock).toHaveBeenCalledWith({ credentials: 'include' })
    })
    expect(initiateMock).not.toHaveBeenCalled()
    expect(storage.set).toHaveBeenCalledWith({ phoneNumber: '07123456789' })
    expect(pushMock).toHaveBeenCalledWith('/check')
  })

  it('initiates SMS when number is changed and handles 400', async () => {
    initiateMock.mockResolvedValue({
      data: undefined,
      error: { detail: 'Bad request' },
      response: { status: 400 },
    })
    const storage = makeStorage('07123456789')
    const user = userEvent.setup()

    render(<RequestNewCodeForm storage={storage as never} paths={paths} />)

    const input = screen.getByLabelText(/Mobile number/i)
    await user.clear(input)
    await user.type(input, '07987654321')
    await user.click(screen.getByRole('button', { name: 'Request a new code' }))

    await waitFor(() => {
      expect(initiateMock).toHaveBeenCalledWith({
        body: { phoneNumber: '07987654321' },
        credentials: 'include',
      })
    })
    expect(resendMock).not.toHaveBeenCalled()
    expect(
      screen.getByText(
        'Enter a phone number, like 01632 960 001, 07700 900 982 or +44 808 157 0192',
      ),
    ).toBeInTheDocument()
  })
})
