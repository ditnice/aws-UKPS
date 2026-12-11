import { initialFormState, ServerValidateError } from '@tanstack/react-form-nextjs'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { errorMessages } from '@/lib/form/errorMessages'

import { cancelPendingEmailChangeAction, updateUserEmailAction } from './serverActions'

// ---- Mocks -----------------------------------------------------------------

const {
  redirectMock,
  updateUserEmailMock,
  cancelPendingEmailChangeMock,
  createServerApiClientMock,
  serverValidateMock,
  getFormStateServerErrorsMock,
  isValidationProblemDetailsMock,
} = vi.hoisted(() => ({
  redirectMock: vi.fn(),
  updateUserEmailMock: vi.fn(),
  cancelPendingEmailChangeMock: vi.fn(),
  createServerApiClientMock: vi.fn(),
  serverValidateMock: vi.fn(),
  getFormStateServerErrorsMock: vi.fn(),
  isValidationProblemDetailsMock: vi.fn(),
}))

vi.mock('next/navigation', () => ({
  RedirectType: { push: 'push', replace: 'replace' },
  redirect: redirectMock,
}))

vi.mock('@/client/generated', () => ({
  updateUserEmail: updateUserEmailMock,
  cancelPendingEmailChange: cancelPendingEmailChangeMock,
}))

vi.mock('@/client/server-api', () => ({
  createServerApiClient: createServerApiClientMock,
}))

vi.mock('@/lib/form/formErrorHandling', () => ({
  getFormStateServerErrors: getFormStateServerErrorsMock,
}))

vi.mock('@/lib/responses/typeGuards', () => ({
  isValidationProblemDetails: isValidationProblemDetailsMock,
}))

vi.mock('./shared', () => ({
  serverValidate: serverValidateMock,
}))

// ---- Tests -----------------------------------------------------------------

describe('updateUserEmailAction', () => {
  const organisationId = 7
  const userId = 123

  const values = {
    email: 'new.email@example.com',
  }

  const formData = new FormData()

  const apiClient = {}

  beforeEach(() => {
    vi.clearAllMocks()

    createServerApiClientMock.mockResolvedValue(apiClient)
    serverValidateMock.mockResolvedValue(values)
    updateUserEmailMock.mockResolvedValue({
      response: { ok: true },
    })
    isValidationProblemDetailsMock.mockReturnValue(false)
  })

  it('updates the email and redirects on success', async () => {
    await updateUserEmailAction(organisationId, userId, false, undefined, formData)

    expect(serverValidateMock).toHaveBeenCalledWith(formData)

    expect(createServerApiClientMock).toHaveBeenCalledOnce()

    expect(updateUserEmailMock).toHaveBeenCalledWith({
      client: apiClient,
      path: { userId },
      body: values,
    })

    expect(redirectMock).toHaveBeenCalledWith(
      '/portal/organisations/7/users/123/details?requestedNewEmail=true',
      'replace',
    )
  })

  it('redirects to manage my details when the user is editing their own email', async () => {
    await updateUserEmailAction(organisationId, userId, true, undefined, formData)

    expect(redirectMock).toHaveBeenCalledWith('/portal/user/me?requestedNewEmail=true', 'replace')
  })

  it('returns an email conflict error when the API responds with 409', async () => {
    updateUserEmailMock.mockResolvedValue({
      response: {
        ok: false,
        status: 409,
      },
    })

    const result = await updateUserEmailAction(organisationId, userId, false, undefined, formData)

    expect(result).toEqual({
      ...initialFormState,
      values,
      errorMap: {
        onServer: {
          fields: {
            value: 'Provided email address conflicts with an existing email.',
          },
        },
      },
    })

    expect(redirectMock).not.toHaveBeenCalled()
  })

  it('returns mapped form errors when the API responds with validation errors', async () => {
    const validationErrors = {
      Email: ['The email address is invalid.'],
    }

    const formErrors = {
      errorMap: {
        onServer: {
          fields: {
            email: 'The email address is invalid.',
          },
        },
      },
    }

    const error = { errors: validationErrors }

    updateUserEmailMock.mockResolvedValue({
      response: {
        ok: false,
        status: 400,
      },
      error,
    })

    isValidationProblemDetailsMock.mockReturnValue(true)
    getFormStateServerErrorsMock.mockReturnValue(formErrors)

    const result = await updateUserEmailAction(organisationId, userId, false, undefined, formData)

    expect(isValidationProblemDetailsMock).toHaveBeenCalledWith(error)

    expect(getFormStateServerErrorsMock).toHaveBeenCalledWith(validationErrors, Object.keys(values))

    expect(result).toEqual({
      ...initialFormState,
      values,
      ...formErrors,
    })

    expect(redirectMock).not.toHaveBeenCalled()
  })

  it('returns a generic error when the API responds with an unexpected error', async () => {
    updateUserEmailMock.mockResolvedValue({
      response: {
        ok: false,
        status: 500,
      },
      error: {
        message: 'Internal server error',
      },
    })

    const result = await updateUserEmailAction(organisationId, userId, false, undefined, formData)

    expect(result).toEqual({
      ...initialFormState,
      values,
      errors: [errorMessages.genericWithRetry],
    })

    expect(redirectMock).not.toHaveBeenCalled()
  })

  it('returns a generic error when the API response is unsuccessful without an error', async () => {
    updateUserEmailMock.mockResolvedValue({
      response: {
        ok: false,
        status: 500,
      },
    })

    const result = await updateUserEmailAction(organisationId, userId, false, undefined, formData)

    expect(result).toEqual({
      ...initialFormState,
      values,
      errors: [errorMessages.genericWithRetry],
    })
  })

  it('returns the form state when server validation fails', async () => {
    const formState = {
      values,
      errors: ['Enter a valid email address.'],
    }

    serverValidateMock.mockRejectedValue(new ServerValidateError({ formState } as never))

    const result = await updateUserEmailAction(organisationId, userId, false, undefined, formData)

    expect(result).toEqual(formState)

    expect(createServerApiClientMock).not.toHaveBeenCalled()
    expect(updateUserEmailMock).not.toHaveBeenCalled()
  })

  it.each([
    ['a non-integer organisation id', 1.5, userId, false],
    ['a non-positive user id', organisationId, -1, false],
    ['a string user id', organisationId, '123', false],
    ['a non-boolean viewingCurrentUser', organisationId, userId, 'true'],
  ])('returns a generic error without calling the API for %s', async (_, orgId, uId, viewing) => {
    const result = await updateUserEmailAction(orgId, uId, viewing, undefined, formData)

    expect(result).toEqual({ ...initialFormState, errors: [errorMessages.genericWithRetry] })
    expect(serverValidateMock).not.toHaveBeenCalled()
    expect(updateUserEmailMock).not.toHaveBeenCalled()
    expect(redirectMock).not.toHaveBeenCalled()
  })

  it('rethrows unexpected exceptions', async () => {
    const error = new Error('Something went wrong')

    serverValidateMock.mockRejectedValue(error)

    await expect(
      updateUserEmailAction(organisationId, userId, false, undefined, formData),
    ).rejects.toThrow(error)

    expect(createServerApiClientMock).not.toHaveBeenCalled()
    expect(updateUserEmailMock).not.toHaveBeenCalled()
  })
})

describe('cancelPendingEmailChangeAction', () => {
  const organisationId = 7
  const userId = 123
  const apiClient = {}

  beforeEach(() => {
    vi.clearAllMocks()

    createServerApiClientMock.mockResolvedValue(apiClient)
    cancelPendingEmailChangeMock.mockResolvedValue({ response: { ok: true } })
  })

  it("cancels the change and redirects to the user's details page", async () => {
    await cancelPendingEmailChangeAction(organisationId, userId, false)

    expect(cancelPendingEmailChangeMock).toHaveBeenCalledWith({
      client: apiClient,
      path: { userId },
    })
    expect(redirectMock).toHaveBeenCalledWith(
      '/portal/organisations/7/users/123/details',
      'replace',
    )
  })

  it('redirects to manage my details when cancelling your own email change', async () => {
    await cancelPendingEmailChangeAction(organisationId, userId, true)

    expect(redirectMock).toHaveBeenCalledWith('/portal/user/me', 'replace')
  })

  it('redirects back to the edit email page with an error when the API call fails', async () => {
    cancelPendingEmailChangeMock.mockResolvedValue({ response: { ok: false }, error: {} })

    await cancelPendingEmailChangeAction(organisationId, userId, false)

    expect(redirectMock).toHaveBeenCalledWith(
      '/portal/organisations/7/users/123/details/edit-details/email?error=true',
      'replace',
    )
  })

  it.each([
    ['a non-integer organisation id', 1.5, userId, false],
    ['a non-positive user id', organisationId, 0, false],
    ['a string user id', organisationId, '123', false],
    ['a non-boolean viewingCurrentUser', organisationId, userId, 1],
  ])('throws without calling the API for %s', async (_, orgId, uId, viewing) => {
    await expect(cancelPendingEmailChangeAction(orgId, uId, viewing)).rejects.toThrow(
      'Invalid cancel pending email change arguments',
    )

    expect(cancelPendingEmailChangeMock).not.toHaveBeenCalled()
    expect(redirectMock).not.toHaveBeenCalled()
  })
})
