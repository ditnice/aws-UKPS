import { render, screen } from '@testing-library/react'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { getConfirmIdentityPageHref } from '@/app/portal/confirm-identity/navigation'
import { CurrentUserInformationDto } from '@/client/generated'
import { fakeCurrentUserInformationDto } from '@/client/generated/@faker-js/faker.gen'
import { getUsersMe } from '@/client/generated/sdk.gen'
import { createServerApiClient } from '@/client/server-api'
import { errorMessages } from '@/lib/form/errorMessages'
import { UserAuthenticationDetails } from '@/lib/users/UserAuthenticationDetails'
import { navigationState } from '@/test-utils/nextNavigation'

import { buildAddBackupMfaLink } from './add-mfa/navigation'
import { buildChangePasswordHref } from './change-password/navigation'
import { buildMyDetailsHref, SearchParams } from './navigation'
import Me from './page'
import { buildUpdateUserMfaLink } from './update-mfa/navigation'
import { buildUpdateUserSmsMfaLink } from './update-sms-mfa/navigation'

vi.mock('@/client/generated/sdk.gen', () => ({
  getUsersMe: vi.fn(),
}))

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

vi.mock('@/client/server-api', () => ({
  createServerApiClient: vi.fn(),
}))

vi.mock('@/lib/users/UserAuthenticationDetails', () => ({
  UserAuthenticationDetails: vi.fn(
    ({ currentUser }: { currentUser: CurrentUserInformationDto }) => (
      <div data-testid="user-authentication-details">{currentUser.userId}</div>
    ),
  ),
}))

vi.mock('@/lib/users/UserDetails', () => ({
  UserDetails: ({ user }: { user: CurrentUserInformationDto }) => (
    <div data-testid="user-details">{user.userId}</div>
  ),
}))

const mockedGetUsersMe = vi.mocked(getUsersMe)
const apiClient = {} as Awaited<ReturnType<typeof createServerApiClient>>

beforeEach(() => {
  vi.mocked(createServerApiClient).mockResolvedValue(apiClient)
})

const exampleUser = fakeCurrentUserInformationDto()

const renderPage = async (searchParams: SearchParams = {}) => {
  // The success alerts are shown once, only when the URL carries the banner parameter
  navigationState.searchParams = new URLSearchParams(
    Object.entries(searchParams).flatMap(([name, value]) =>
      typeof value === 'string' ? [[name, value]] : [],
    ),
  )
  render(await Me({ searchParams: Promise.resolve(searchParams) }))
}

describe('Me (direct invocation)', () => {
  it('renders the page header', async () => {
    mockedGetUsersMe.mockResolvedValue({
      data: exampleUser,
    } as Awaited<ReturnType<typeof getUsersMe>>)

    await renderPage()

    expect(screen.getByRole('heading', { level: 1, name: 'Manage details' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Back' })).toBeInTheDocument()
  })

  it("renders the current user's sign in method and personal details", async () => {
    mockedGetUsersMe.mockResolvedValue({
      data: exampleUser,
    } as Awaited<ReturnType<typeof getUsersMe>>)

    await renderPage()

    expect(getUsersMe).toHaveBeenCalledExactlyOnceWith({ client: apiClient })
    expect(screen.getByTestId('user-authentication-details')).toHaveTextContent(
      exampleUser.userId.toString(),
    )
    expect(screen.getByTestId('user-details')).toHaveTextContent(exampleUser.userId.toString())
  })

  it('passes the sign in method actions to UserAuthenticationDetails', async () => {
    mockedGetUsersMe.mockResolvedValue({
      data: exampleUser,
    } as Awaited<ReturnType<typeof getUsersMe>>)

    await renderPage()

    const changePasswordHref = buildChangePasswordHref()
    const confirmIdentityHref = getConfirmIdentityPageHref({ returnTo: changePasswordHref })
    expect(vi.mocked(UserAuthenticationDetails)).toHaveBeenCalledWith(
      {
        currentUser: exampleUser,
        actions: {
          changePassword: confirmIdentityHref,
          changeMfa: {
            primary: getConfirmIdentityPageHref({ returnTo: buildUpdateUserMfaLink() }),
            secondary: getConfirmIdentityPageHref({ returnTo: buildUpdateUserSmsMfaLink() }),
          },
          addBackupMfa: buildAddBackupMfaLink(exampleUser.mfaInformation),
        },
      },
      undefined,
    )
  })

  it('renders an error when the current user cannot be retrieved', async () => {
    mockedGetUsersMe.mockResolvedValue({
      data: undefined,
    } as Awaited<ReturnType<typeof getUsersMe>>)

    await renderPage()

    expect(screen.getByRole('alert')).toHaveTextContent(errorMessages.failedToRetrieveCurrentUser)
    expect(screen.queryByTestId('user-authentication-details')).not.toBeInTheDocument()
    expect(screen.queryByTestId('user-details')).not.toBeInTheDocument()
  })

  it('renders an error when the request returns an error', async () => {
    mockedGetUsersMe.mockResolvedValue({
      data: exampleUser,
      error: { title: 'error' },
    } as unknown as Awaited<ReturnType<typeof getUsersMe>>)

    await renderPage()

    expect(screen.getByRole('alert')).toHaveTextContent(errorMessages.failedToRetrieveCurrentUser)
    expect(screen.queryByTestId('user-details')).not.toBeInTheDocument()
  })

  it.each(['true', 'TRUE'])('renders the success alert when updated is %s', async (updated) => {
    mockedGetUsersMe.mockResolvedValue({
      data: exampleUser,
    } as Awaited<ReturnType<typeof getUsersMe>>)

    await renderPage({ updated })

    expect(
      screen.getByRole('heading', { level: 3, name: 'Details changed successfully' }),
    ).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'manage my details' })).toHaveAttribute(
      'href',
      buildMyDetailsHref(),
    )
  })

  it('links to manage my details in the MFA updated alert', async () => {
    mockedGetUsersMe.mockResolvedValue({
      data: exampleUser,
    } as Awaited<ReturnType<typeof getUsersMe>>)

    await renderPage({ mfaUpdated: 'totp' })

    expect(screen.getByRole('link', { name: 'manage my details' })).toHaveAttribute(
      'href',
      buildMyDetailsHref(),
    )
  })

  it.each([
    { mfaUpdated: 'totp', message: 'Your authentication device has been updated.' },
    { mfaUpdated: 'sms', message: 'Your SMS authenticator has been updated.' },
  ])('names the updated method when mfaUpdated is $mfaUpdated', async ({ mfaUpdated, message }) => {
    mockedGetUsersMe.mockResolvedValue({
      data: exampleUser,
    } as Awaited<ReturnType<typeof getUsersMe>>)

    await renderPage({ mfaUpdated })

    expect(screen.getByText(message)).toBeInTheDocument()
  })

  it.each(['true', 'TRUE'])(
    'renders the email updated alert when requestedNewEmail is %s',
    async (requestedNewEmail) => {
      mockedGetUsersMe.mockResolvedValue({
        data: exampleUser,
      } as Awaited<ReturnType<typeof getUsersMe>>)

      await renderPage({ requestedNewEmail })

      expect(
        screen.getByRole('heading', { level: 3, name: 'Email update requested' }),
      ).toBeInTheDocument()
    },
  )

  it.each([undefined, 'false', 'yes'])(
    'does not render the success alert when updated is %s',
    async (updated) => {
      mockedGetUsersMe.mockResolvedValue({
        data: exampleUser,
      } as Awaited<ReturnType<typeof getUsersMe>>)

      await renderPage({ updated })

      expect(screen.queryByText('Details changed successfully')).not.toBeInTheDocument()
    },
  )
})
