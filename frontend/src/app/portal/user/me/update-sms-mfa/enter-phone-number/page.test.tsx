import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { errorMessages } from '@/lib/form/errorMessages'

import EnterPhoneNumber from './page'

const { mockPush, mockInitiateUpdateSmsMfa, mockStorageSet } = vi.hoisted(() => ({
  mockPush: vi.fn(),
  mockInitiateUpdateSmsMfa: vi.fn(),
  mockStorageSet: vi.fn(),
}))

vi.mock('next/navigation', () => ({
  useRouter: () => ({
    push: mockPush,
  }),
}))

vi.mock('@/client/generated/sdk.gen', () => ({
  initiateUpdateSmsMultiFactorAuthentication: mockInitiateUpdateSmsMfa,
}))

vi.mock('../_lib/changeSmsMfaStorage', () => ({
  changeSmsMfaStorage: {
    set: mockStorageSet,
  },
}))

vi.mock('../../navigation', () => ({
  buildMyDetailsHref: () => '/my-details',
}))

const VALID_PHONE_NUMBER = '07123212321'
const INTERNATIONAL_PHONE_NUMBER = '+447532123432'
const GENERIC_ERROR = 'We could not update your phone number. Try again later.'

const renderPage = () => {
  const user = userEvent.setup()

  render(<EnterPhoneNumber />)

  return {
    user,
    phoneInput: screen.getByRole('textbox', {
      name: /phone number/i,
    }),
    continueButton: screen.getByRole('button', {
      name: 'Continue',
    }),
  }
}

describe('Enter phone number page', () => {
  beforeEach(() => {
    vi.resetAllMocks()

    mockInitiateUpdateSmsMfa.mockResolvedValue({
      data: {},
    })
  })

  describe('initial render', () => {
    it('renders the page heading', () => {
      renderPage()

      expect(
        screen.getByRole('heading', {
          name: 'Change phone number',
          level: 1,
        }),
      ).toBeInTheDocument()
    })

    it('renders a back link to manage my details', () => {
      renderPage()

      expect(screen.getByRole('link', { name: /back/i })).toHaveAttribute('href', '/my-details')
    })

    it('renders the explanatory text', () => {
      renderPage()

      expect(
        screen.getByText(
          'Text messages will be sent to this phone to verify your identity when you sign in. We will send a security code to this number to confirm the change.',
        ),
      ).toBeInTheDocument()
    })

    it('renders the caution banner', () => {
      renderPage()

      expect(screen.getByRole('alert')).toHaveTextContent(
        'If you continue, your current authentication device will be removed',
      )

      expect(screen.getByRole('alert')).toHaveTextContent(
        'Setting up a new authentication device will replace your current method and you cannot undo this.',
      )
    })

    it('links to the manage my details page from the caution alert', () => {
      renderPage()

      const link = screen.getByRole('link', { name: /manage my details/i })

      expect(link).toHaveAttribute('href', '/my-details')
    })

    it('renders an empty phone number input', () => {
      const { phoneInput } = renderPage()

      expect(phoneInput).toBeInTheDocument()
      expect(phoneInput).toHaveValue('')
      expect(phoneInput).toHaveAttribute('type', 'tel')
      expect(phoneInput).toHaveAttribute('autocomplete', 'tel')
    })

    it('renders the phone number hint', () => {
      renderPage()

      expect(
        screen.getByText('For international numbers include a country code.'),
      ).toBeInTheDocument()
    })

    it('renders an enabled continue button', () => {
      const { continueButton } = renderPage()

      expect(continueButton).toBeEnabled()
      expect(continueButton).toHaveAttribute('type', 'submit')
    })

    it('does not render validation errors initially', () => {
      renderPage()

      expect(screen.queryByText(errorMessages.personalPhoneRequired)).not.toBeInTheDocument()

      expect(screen.queryByText(errorMessages.phoneFormat)).not.toBeInTheDocument()

      expect(screen.getAllByRole('alert')).toHaveLength(1)
      expect(screen.getByRole('alert')).toHaveAttribute('data-component', 'alert--caution')
    })

    it('does not initiate an MFA update on initial render', () => {
      renderPage()

      expect(mockInitiateUpdateSmsMfa).not.toHaveBeenCalled()
      expect(mockStorageSet).not.toHaveBeenCalled()
      expect(mockPush).not.toHaveBeenCalled()
    })
  })

  describe('form validation', () => {
    it('shows a required error when the phone number is empty', async () => {
      const { user, continueButton } = renderPage()

      await user.click(continueButton)

      expect(await screen.findByText(errorMessages.personalPhoneRequired)).toBeInTheDocument()

      expect(mockInitiateUpdateSmsMfa).not.toHaveBeenCalled()
      expect(mockStorageSet).not.toHaveBeenCalled()
      expect(mockPush).not.toHaveBeenCalled()
    })

    it('shows a required error when the phone number contains only whitespace', async () => {
      const { user, phoneInput, continueButton } = renderPage()

      await user.type(phoneInput, '   ')
      await user.click(continueButton)

      expect(await screen.findByText(errorMessages.personalPhoneRequired)).toBeInTheDocument()

      expect(mockInitiateUpdateSmsMfa).not.toHaveBeenCalled()
    })

    it.each(['123', 'abcdefghijk', '07700', '+999123456789'])(
      'shows a format error for an invalid phone number: %s',
      async (phoneNumber) => {
        const { user, phoneInput, continueButton } = renderPage()

        await user.type(phoneInput, phoneNumber)
        await user.click(continueButton)

        expect(await screen.findByText(errorMessages.phoneFormat)).toBeInTheDocument()

        expect(mockInitiateUpdateSmsMfa).not.toHaveBeenCalled()
        expect(mockStorageSet).not.toHaveBeenCalled()
        expect(mockPush).not.toHaveBeenCalled()
      },
    )

    it('does not validate the phone number before the first submission', async () => {
      const { user, phoneInput } = renderPage()

      await user.type(phoneInput, '123')
      await user.tab()

      expect(screen.queryByText(errorMessages.phoneFormat)).not.toBeInTheDocument()
    })

    it('clears the validation error when a valid phone number is entered and the input is blurred', async () => {
      const { user, phoneInput, continueButton } = renderPage()

      await user.type(phoneInput, '123')
      await user.click(continueButton)

      expect(await screen.findByText(errorMessages.phoneFormat)).toBeInTheDocument()

      await user.clear(phoneInput)
      await user.type(phoneInput, VALID_PHONE_NUMBER)
      await user.tab()

      await waitFor(() => {
        expect(screen.queryByText(errorMessages.phoneFormat)).not.toBeInTheDocument()
      })

      expect(mockInitiateUpdateSmsMfa).not.toHaveBeenCalled()
    })
  })

  describe('successful submission', () => {
    it('initiates the SMS MFA update with the entered phone number', async () => {
      const { user, phoneInput, continueButton } = renderPage()

      await user.type(phoneInput, VALID_PHONE_NUMBER)
      await user.click(continueButton)

      await waitFor(() => {
        expect(mockInitiateUpdateSmsMfa).toHaveBeenCalledWith({
          body: {
            phoneNumber: VALID_PHONE_NUMBER,
          },
          credentials: 'include',
        })
      })

      expect(mockInitiateUpdateSmsMfa).toHaveBeenCalledTimes(1)
    })

    it('accepts a valid international phone number', async () => {
      const { user, phoneInput, continueButton } = renderPage()

      await user.type(phoneInput, INTERNATIONAL_PHONE_NUMBER)
      await user.click(continueButton)

      await waitFor(() => {
        expect(mockInitiateUpdateSmsMfa).toHaveBeenCalledWith({
          body: {
            phoneNumber: INTERNATIONAL_PHONE_NUMBER,
          },
          credentials: 'include',
        })
      })
    })

    it('trims whitespace from the phone number before submitting', async () => {
      const { user, phoneInput, continueButton } = renderPage()

      await user.type(phoneInput, `  ${VALID_PHONE_NUMBER}  `)
      await user.click(continueButton)

      await waitFor(() => {
        expect(mockInitiateUpdateSmsMfa).toHaveBeenCalledWith({
          body: {
            phoneNumber: VALID_PHONE_NUMBER,
          },
          credentials: 'include',
        })

        expect(mockStorageSet).toHaveBeenCalledWith({
          phoneNumber: VALID_PHONE_NUMBER,
        })
      })
    })

    it('stores the phone number following a successful submission', async () => {
      const { user, phoneInput, continueButton } = renderPage()

      await user.type(phoneInput, VALID_PHONE_NUMBER)
      await user.click(continueButton)

      await waitFor(() => {
        expect(mockStorageSet).toHaveBeenCalledWith({
          phoneNumber: VALID_PHONE_NUMBER,
        })
      })

      expect(mockStorageSet).toHaveBeenCalledTimes(1)
    })

    it('navigates to the check your phone page following a successful submission', async () => {
      const { user, phoneInput, continueButton } = renderPage()

      await user.type(phoneInput, VALID_PHONE_NUMBER)
      await user.click(continueButton)

      await waitFor(() => {
        expect(mockPush).toHaveBeenCalledWith('/portal/user/me/update-sms-mfa/check-your-phone')
      })

      expect(mockPush).toHaveBeenCalledTimes(1)
    })
  })

  describe('error handling', () => {
    it('shows a phone number format error when the API returns a 400 response', async () => {
      mockInitiateUpdateSmsMfa.mockResolvedValueOnce({
        error: {
          detail: 'Invalid phone number',
        },
        response: {
          status: 400,
        },
      })

      const { user, phoneInput, continueButton } = renderPage()

      await user.type(phoneInput, VALID_PHONE_NUMBER)
      await user.click(continueButton)

      await waitFor(() => {
        expect(mockInitiateUpdateSmsMfa).toHaveBeenCalledTimes(1)
        expect(mockInitiateUpdateSmsMfa).toHaveBeenCalledWith({
          body: {
            phoneNumber: VALID_PHONE_NUMBER,
          },
          credentials: 'include',
        })
      })

      expect(await screen.findByText(errorMessages.phoneFormat)).toBeInTheDocument()

      expect(screen.queryByText('Invalid phone number')).not.toBeInTheDocument()

      expect(screen.queryByText(GENERIC_ERROR)).not.toBeInTheDocument()

      expect(mockStorageSet).not.toHaveBeenCalled()
      expect(mockPush).not.toHaveBeenCalled()
    })

    it('shows the error detail returned by the API', async () => {
      const errorDetail = 'Unable to update SMS authentication.'

      mockInitiateUpdateSmsMfa.mockResolvedValueOnce({
        error: {
          detail: errorDetail,
        },
        response: {
          status: 500,
        },
      })

      const { user, phoneInput, continueButton } = renderPage()

      await user.type(phoneInput, VALID_PHONE_NUMBER)
      await user.click(continueButton)

      expect(await screen.findByText(errorDetail)).toBeInTheDocument()

      expect(mockStorageSet).not.toHaveBeenCalled()
      expect(mockPush).not.toHaveBeenCalled()
    })

    it('falls back to a generic error when the API does not return an error detail', async () => {
      mockInitiateUpdateSmsMfa.mockResolvedValueOnce({
        error: {},
        response: {
          status: 500,
        },
      })

      const { user, phoneInput, continueButton } = renderPage()

      await user.type(phoneInput, VALID_PHONE_NUMBER)
      await user.click(continueButton)

      expect(await screen.findByText(GENERIC_ERROR)).toBeInTheDocument()

      expect(mockStorageSet).not.toHaveBeenCalled()
      expect(mockPush).not.toHaveBeenCalled()
    })

    it('shows a generic error when the API request throws an exception', async () => {
      mockInitiateUpdateSmsMfa.mockRejectedValueOnce(new Error('Network error'))

      const { user, phoneInput, continueButton } = renderPage()

      await user.type(phoneInput, VALID_PHONE_NUMBER)
      await user.click(continueButton)

      expect(await screen.findByText(GENERIC_ERROR)).toBeInTheDocument()

      expect(mockStorageSet).not.toHaveBeenCalled()
      expect(mockPush).not.toHaveBeenCalled()
    })

    it('preserves the entered phone number following an API error', async () => {
      mockInitiateUpdateSmsMfa.mockRejectedValueOnce(new Error('Network error'))

      const { user, phoneInput, continueButton } = renderPage()

      await user.type(phoneInput, VALID_PHONE_NUMBER)
      await user.click(continueButton)

      expect(await screen.findByText(GENERIC_ERROR)).toBeInTheDocument()

      expect(phoneInput).toHaveValue(VALID_PHONE_NUMBER)
    })

    it('allows the user to retry following a failed submission', async () => {
      mockInitiateUpdateSmsMfa.mockRejectedValueOnce(new Error('Network error'))

      const { user, phoneInput, continueButton } = renderPage()

      await user.type(phoneInput, VALID_PHONE_NUMBER)
      await user.click(continueButton)

      expect(await screen.findByText(GENERIC_ERROR)).toBeInTheDocument()

      await user.click(continueButton)

      await waitFor(() => {
        expect(mockInitiateUpdateSmsMfa).toHaveBeenCalledTimes(2)

        expect(mockStorageSet).toHaveBeenCalledWith({
          phoneNumber: VALID_PHONE_NUMBER,
        })

        expect(mockPush).toHaveBeenCalledWith('/portal/user/me/update-sms-mfa/check-your-phone')

        expect(screen.queryByText(GENERIC_ERROR)).not.toBeInTheDocument()
      })
    })
  })
})
