import { cleanup, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { getConfirmIdentityPageHref } from '@/app/portal/confirm-identity/navigation'
import type { MfaInformationDto, UserInformationAdminViewDto } from '@/client/generated'
import {
  fakeProblemDetails,
  fakeUserInformationAdminViewDto,
} from '@/client/generated/@faker-js/faker.gen'
import { errorMessages } from '@/lib/form/errorMessages'
import { fakeAuthAppSet, fakeSmsSet, unknownMfaInformation } from '@/test-utils/mfaInformation'
import { navigationState, notFoundError } from '@/test-utils/nextNavigation'

import { buildConfirmResetUsersMfaHref } from '../mfa-reset/navigations'

import { getUser } from './dataRetrieval'
import { SearchParams } from './navigation'
import Page from './page'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

vi.mock('./dataRetrieval', () => ({
  getUser: vi.fn(),
}))

const resetMfaButtonName = 'Reset authenticator'

const user: UserInformationAdminViewDto = {
  ...fakeUserInformationAdminViewDto(),
  mfaInformation: { authApp: { $type: 'notEnabled' }, sms: fakeSmsSet() },
}

const mockOtherUser = (overrides: Partial<typeof user> = {}) =>
  vi.mocked(getUser).mockResolvedValue({
    user: { ...user, ...overrides },
    error: undefined,
    viewingCurrentUser: false,
  })

const renderPage = async ({
  params = { id: '12', userId: '34' },
  searchParams = {},
}: {
  params?: { id: string; userId: string }
  searchParams?: SearchParams
} = {}) => {
  // Alerts only show when their parameter is in the client URL as well as the server's searchParams
  navigationState.searchParams = new URLSearchParams(searchParams)
  const page = await Page({
    params: Promise.resolve(params),
    searchParams: Promise.resolve(searchParams),
  })
  render(page)
}

beforeEach(() => {
  mockOtherUser()
})

afterEach(cleanup)

describe('User details page', () => {
  it('requests the user within the organisation', async () => {
    await renderPage()

    expect(getUser).toHaveBeenCalledExactlyOnceWith(12, 34)
  })

  it('renders the heading', async () => {
    await renderPage()

    expect(screen.getByRole('heading', { level: 1 }).textContent).toBe('Manage details')
  })

  it('throws not found for invalid params without fetching the user', async () => {
    await expect(renderPage({ params: { id: 'abc', userId: '34' } })).rejects.toThrow(notFoundError)
    expect(getUser).not.toHaveBeenCalled()
  })

  it.each([
    [
      'an error is returned',
      { user: undefined, error: fakeProblemDetails(), viewingCurrentUser: false },
    ],
    ['no user is returned', { user: undefined, error: undefined, viewingCurrentUser: false }],
  ])('renders an error state and no reset button when %s', async (_, result) => {
    vi.mocked(getUser).mockResolvedValue(result)

    await renderPage()

    expect(screen.getByText(errorMessages.failedToRetrieveUser)).toBeVisible()
    expect(screen.queryByRole('link', { name: resetMfaButtonName })).toBeNull()
  })

  describe('reset MFA button', () => {
    it.each<[string, MfaInformationDto]>([
      ['SMS', { authApp: { $type: 'notEnabled' }, sms: fakeSmsSet() }],
      ['authenticator app', { authApp: fakeAuthAppSet(), sms: { $type: 'notEnabled' } }],
      ['both', { authApp: fakeAuthAppSet(), sms: fakeSmsSet() }],
    ])('links to the MFA reset page when the user has %s MFA', async (_, mfaInformation) => {
      mockOtherUser({ mfaInformation })

      await renderPage()

      expect(screen.getByRole('link', { name: resetMfaButtonName })).toHaveAttribute(
        'href',
        getConfirmIdentityPageHref({
          returnTo: buildConfirmResetUsersMfaHref({ organisationId: 12, userId: 34 }),
        }),
      )
    })

    it.each<[string, MfaInformationDto]>([
      ['has no MFA set up', { authApp: { $type: 'notEnabled' }, sms: { $type: 'notEnabled' } }],
      ['has unknown MFA', unknownMfaInformation],
    ])('is hidden when the user %s', async (_, mfaInformation) => {
      mockOtherUser({ mfaInformation })

      await renderPage()

      expect(screen.queryByRole('link', { name: resetMfaButtonName })).toBeNull()
    })

    it('is hidden when viewing your own details', async () => {
      vi.mocked(getUser).mockResolvedValue({ user, viewingCurrentUser: true })

      await renderPage()

      expect(screen.queryByRole('link', { name: resetMfaButtonName })).toBeNull()
    })
  })

  describe('alerts', () => {
    it('shows no alerts without search params', async () => {
      await renderPage()

      expect(screen.queryByRole('heading', { level: 3 })).toBeNull()
    })

    it.each<[string, SearchParams, string]>([
      ['details were updated', { updated: 'true' }, 'User details changed successfully'],
      ['a new email was requested', { requestedNewEmail: 'true' }, 'Email update requested'],
      [
        'MFA was reset and the email sent',
        { mfaReset: 'emailSent' },
        'Multi-factor authentication reset',
      ],
      [
        'MFA was reset but the email was not sent',
        { mfaReset: 'emailNotSent' },
        'Multi-factor authentication reset, but we couldn’t email the user',
      ],
      [
        'the account to reset MFA for was not found',
        { mfaReset: 'accountNotFound' },
        'Multi-factor authentication not reset',
      ],
    ])('shows an alert when %s', async (_, searchParams, heading) => {
      await renderPage({ searchParams })

      expect(screen.getByRole('heading', { level: 3, name: heading })).toBeVisible()
    })

    it('ignores an unrecognised MFA reset outcome', async () => {
      await renderPage({ searchParams: { mfaReset: 'somethingElse' } })

      expect(screen.queryByRole('heading', { level: 3 })).toBeNull()
    })
  })
})
