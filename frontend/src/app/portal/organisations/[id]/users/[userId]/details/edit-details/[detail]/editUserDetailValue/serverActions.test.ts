import { initialFormState, ServerValidateError } from '@tanstack/react-form-nextjs'
import { redirect } from 'next/navigation'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { updateUserDetails } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { errorMessages } from '@/lib/form/errorMessages'
import { getFormStateServerErrors } from '@/lib/form/formErrorHandling'
import { isValidationProblemDetails } from '@/lib/responses/typeGuards'

import { updateUserDetailsAction } from './serverActions'
import { serverValidate } from './shared'

vi.mock('next/navigation', () => ({
  RedirectType: { push: 'push', replace: 'replace' },
  redirect: vi.fn(),
}))

vi.mock('@/client/generated', () => ({
  updateUserDetails: vi.fn(),
}))

vi.mock('@/client/server-api', () => ({
  createServerApiClient: vi.fn(),
}))

vi.mock('@/lib/form/formErrorHandling', () => ({
  getFormStateServerErrors: vi.fn(),
}))

vi.mock('@/lib/responses/typeGuards', () => ({
  isValidationProblemDetails: vi.fn(),
}))

vi.mock('./shared', () => ({
  serverValidate: vi.fn(),
}))

describe('updateUserDetailsAction', () => {
  const organisationId = 7
  const userId = 42
  const formData = new FormData()
  const values = { property: 'FullName', value: 'Jane Doe' }
  const fakeClient = { id: 'fake-client' }

  beforeEach(() => {
    vi.resetAllMocks()

    vi.mocked(serverValidate).mockResolvedValue(values as never)
    vi.mocked(createServerApiClient).mockResolvedValue(fakeClient as never)
    vi.mocked(isValidationProblemDetails).mockReturnValue(false)
    // Real Next.js redirect() throws; mimic that so code after it doesn't run
    vi.mocked(redirect).mockImplementation(() => {
      throw new Error('NEXT_REDIRECT')
    })
  })

  describe('bound arguments', () => {
    it.each([
      ['a non-integer organisation id', 1.5, userId, false],
      ['a non-positive user id', organisationId, 0, false],
      ['a string user id', organisationId, '42', false],
      ['a non-boolean viewingCurrentUser', organisationId, userId, 'true'],
    ])('returns a generic error without calling the API for %s', async (_, orgId, uId, viewing) => {
      const result = await updateUserDetailsAction(orgId, uId, viewing, undefined, formData)

      expect(result).toEqual({ ...initialFormState, errors: [errorMessages.genericWithRetry] })
      expect(serverValidate).not.toHaveBeenCalled()
      expect(updateUserDetails).not.toHaveBeenCalled()
      expect(redirect).not.toHaveBeenCalled()
    })
  })

  describe('validation', () => {
    it('validates the submitted form data', async () => {
      vi.mocked(updateUserDetails).mockResolvedValue({
        error: undefined,
        response: { ok: true },
      } as never)

      await expect(
        updateUserDetailsAction(organisationId, userId, false, undefined, formData),
      ).rejects.toThrow('NEXT_REDIRECT')

      expect(serverValidate).toHaveBeenCalledWith(formData)
    })

    it('returns the form state and skips the API call when server validation fails', async () => {
      const formState = { ...initialFormState, errors: ['Invalid'] }
      vi.mocked(serverValidate).mockRejectedValue(new ServerValidateError({ formState } as never))

      const result = await updateUserDetailsAction(
        organisationId,
        userId,
        false,
        undefined,
        formData,
      )

      expect(result).toBe(formState)
      expect(updateUserDetails).not.toHaveBeenCalled()
      expect(redirect).not.toHaveBeenCalled()
    })

    it('rethrows errors that are not ServerValidateError', async () => {
      const error = new Error('boom')
      vi.mocked(serverValidate).mockRejectedValue(error)

      await expect(
        updateUserDetailsAction(organisationId, userId, false, undefined, formData),
      ).rejects.toBe(error)

      expect(updateUserDetails).not.toHaveBeenCalled()
    })
  })

  describe('API call', () => {
    it('calls updateUserDetails with the server client, user id and validated values', async () => {
      vi.mocked(updateUserDetails).mockResolvedValue({
        error: undefined,
        response: { ok: true },
      } as never)

      await expect(
        updateUserDetailsAction(organisationId, userId, false, undefined, formData),
      ).rejects.toThrow('NEXT_REDIRECT')

      expect(createServerApiClient).toHaveBeenCalledTimes(1)
      expect(updateUserDetails).toHaveBeenCalledWith({
        client: fakeClient,
        path: { userId },
        body: values,
      })
    })
  })

  describe('success', () => {
    it.each([
      ['FullName', false, '/portal/organisations/7/users/42/details?updated=true'],
      ['WorkPhone', false, '/portal/organisations/7/users/42/details?updated=true'],
      ['FullName', true, '/portal/user/me?updated=true'],
      ['WorkPhone', true, '/portal/user/me?updated=true'],
    ] as const)(
      'redirects a %s change (editing own details: %s) to %s',
      async (property, currentUser, expected) => {
        vi.mocked(serverValidate).mockResolvedValue({ property, value: 'x' } as never)
        vi.mocked(updateUserDetails).mockResolvedValue({
          error: undefined,
          response: { ok: true },
        } as never)

        await expect(
          updateUserDetailsAction(organisationId, userId, currentUser, undefined, formData),
        ).rejects.toThrow('NEXT_REDIRECT')

        expect(redirect).toHaveBeenCalledWith(expected, 'replace')
      },
    )

    it('does not treat a redirect as an error response', async () => {
      vi.mocked(updateUserDetails).mockResolvedValue({
        error: undefined,
        response: { ok: true },
      } as never)

      await expect(
        updateUserDetailsAction(organisationId, userId, false, undefined, formData),
      ).rejects.toThrow('NEXT_REDIRECT')

      expect(isValidationProblemDetails).not.toHaveBeenCalled()
    })
  })

  describe('API validation errors', () => {
    it('returns the submitted values merged with mapped server errors', async () => {
      const apiErrors = { firstName: ['First name is required'] }
      const mappedErrors = {
        errors: [],
        errorMap: { onServer: { fields: apiErrors } },
      }

      vi.mocked(updateUserDetails).mockResolvedValue({
        error: { errors: apiErrors },
        response: { ok: false },
      } as never)
      vi.mocked(isValidationProblemDetails).mockReturnValue(true)
      vi.mocked(getFormStateServerErrors).mockReturnValue(mappedErrors as never)

      const result = await updateUserDetailsAction(
        organisationId,
        userId,
        false,
        undefined,
        formData,
      )

      expect(getFormStateServerErrors).toHaveBeenCalledWith(apiErrors, Object.keys(values))
      expect(result).toEqual({ ...initialFormState, values, ...mappedErrors })
      expect(redirect).not.toHaveBeenCalled()
    })
  })

  describe('unexpected errors', () => {
    it('returns a generic error when the API returns a non-validation error', async () => {
      vi.mocked(updateUserDetails).mockResolvedValue({
        error: { title: 'Internal Server Error' },
        response: { ok: false },
      } as never)

      const result = await updateUserDetailsAction(
        organisationId,
        userId,
        false,
        undefined,
        formData,
      )

      expect(result).toEqual({
        ...initialFormState,
        values,
        errors: [errorMessages.genericWithRetry],
      })
      expect(getFormStateServerErrors).not.toHaveBeenCalled()
      expect(redirect).not.toHaveBeenCalled()
    })

    it('returns a generic error when the response is not ok and there is no error body', async () => {
      vi.mocked(updateUserDetails).mockResolvedValue({
        error: undefined,
        response: { ok: false },
      } as never)

      const result = await updateUserDetailsAction(
        organisationId,
        userId,
        false,
        undefined,
        formData,
      )

      expect(result).toEqual({
        ...initialFormState,
        values,
        errors: [errorMessages.genericWithRetry],
      })
    })

    it('returns a generic error when there is no response at all', async () => {
      vi.mocked(updateUserDetails).mockResolvedValue({
        error: undefined,
        response: undefined,
      } as never)

      const result = await updateUserDetailsAction(
        organisationId,
        userId,
        false,
        undefined,
        formData,
      )

      expect(result).toEqual({
        ...initialFormState,
        values,
        errors: [errorMessages.genericWithRetry],
      })
    })

    it('rethrows when the API call itself throws', async () => {
      const error = new Error('network down')
      vi.mocked(updateUserDetails).mockRejectedValue(error)

      await expect(
        updateUserDetailsAction(organisationId, userId, false, undefined, formData),
      ).rejects.toBe(error)
    })

    it('rethrows when creating the API client fails', async () => {
      const error = new Error('no session')
      vi.mocked(createServerApiClient).mockRejectedValue(error)

      await expect(
        updateUserDetailsAction(organisationId, userId, false, undefined, formData),
      ).rejects.toBe(error)
      expect(updateUserDetails).not.toHaveBeenCalled()
    })
  })
})
