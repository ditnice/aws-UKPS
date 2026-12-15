import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'

import type { CurrentUserInformationDto, MfaInformationDto } from '@/client/generated'
import { fakeCurrentUserInformationDto } from '@/client/generated/@faker-js/faker.gen'
import { fakeAuthAppSet, fakeSmsSet, unknownMfaInformation } from '@/test-utils/mfaInformation'

import { UserAuthenticationDetails } from './UserAuthenticationDetails'

const sms = { ...fakeSmsSet(), phoneNumber: '+44******0123' }

const bothMfa: MfaInformationDto = {
  authApp: fakeAuthAppSet(),
  sms,
}

const userWith = (mfaInformation: MfaInformationDto): CurrentUserInformationDto => ({
  ...fakeCurrentUserInformationDto(),
  mfaInformation,
})

const user = userWith(bothMfa)

const actions = {
  changePassword: '/change-password',
  changeMfa: {
    primary: '/change-primary-mfa',
    secondary: '/change-backup-mfa',
  },
}

describe('UserAuthenticationDetails', () => {
  it('renders an error when the current user cannot be retrieved', () => {
    render(<UserAuthenticationDetails currentUser={undefined} />)

    expect(screen.getByTestId('failed-user-retrieval')).toBeInTheDocument()
  })

  it('renders the sign in method rows', () => {
    render(<UserAuthenticationDetails currentUser={user} />)

    expect(screen.getByRole('heading', { level: 2, name: 'Sign in method' })).toBeInTheDocument()
    expect(screen.getByText('Password')).toBeInTheDocument()
    expect(screen.getByText('Authentication device')).toBeInTheDocument()
    expect(screen.getByText('Sms authenticator')).toBeInTheDocument()
  })

  it('renders the SMS phone number', () => {
    render(<UserAuthenticationDetails currentUser={user} />)

    expect(screen.getByText('Mobile number (+44******0123)')).toBeInTheDocument()
  })

  it('renders the added dates formatted in en-GB', () => {
    render(
      <UserAuthenticationDetails
        currentUser={userWith({
          authApp: { $type: 'set', updatedAt: '2025-07-09T10:00:00Z' },
          sms: { ...sms, updatedAt: '2025-12-31T23:30:00Z' },
        })}
      />,
    )

    expect(screen.getByText('Added 9 July 2025')).toBeInTheDocument()
    expect(screen.getByText('Added 31 December 2025')).toBeInTheDocument()
  })

  it('renders enabled when the added date is not recorded', () => {
    render(
      <UserAuthenticationDetails
        currentUser={userWith({
          authApp: { $type: 'set', updatedAt: null },
          sms: { ...sms, updatedAt: null },
        })}
      />,
    )

    expect(screen.getAllByText('Enabled')).toHaveLength(2)
    expect(screen.queryByText(/Added/)).not.toBeInTheDocument()
  })

  it.each<[string, MfaInformationDto, boolean, boolean]>([
    [
      'only an authenticator app',
      { authApp: fakeAuthAppSet(), sms: { $type: 'notEnabled' } },
      true,
      false,
    ],
    ['only SMS', { authApp: { $type: 'notEnabled' }, sms }, false, true],
    ['unknown MFA', unknownMfaInformation, true, true],
  ])('renders the expected MFA rows for %s', (_, mfaInformation, showsAuthApp, showsSms) => {
    render(<UserAuthenticationDetails currentUser={userWith(mfaInformation)} />)

    expect(screen.queryByText('Authentication device') !== null).toBe(showsAuthApp)
    expect(screen.queryByText('Sms authenticator') !== null).toBe(showsSms)
  })

  it('renders no actions when none are provided', () => {
    render(<UserAuthenticationDetails currentUser={user} />)

    expect(screen.queryAllByRole('link')).toHaveLength(0)
  })

  it('renders each action with its provided href', () => {
    render(<UserAuthenticationDetails currentUser={user} actions={actions} />)

    expect(screen.getByRole('link', { name: 'Change password' })).toHaveAttribute(
      'href',
      actions.changePassword,
    )
    expect(screen.getByRole('link', { name: 'Change update-primary-method' })).toHaveAttribute(
      'href',
      actions.changeMfa.primary,
    )
    expect(screen.getByRole('link', { name: 'Change update-backup-method' })).toHaveAttribute(
      'href',
      actions.changeMfa.secondary,
    )
  })

  it('only renders the actions that are provided', () => {
    render(
      <UserAuthenticationDetails
        currentUser={user}
        actions={{ changeMfa: { primary: actions.changeMfa.primary } }}
      />,
    )

    expect(screen.getAllByRole('link')).toHaveLength(1)
    expect(screen.getByRole('link', { name: 'Change update-primary-method' })).toHaveAttribute(
      'href',
      actions.changeMfa.primary,
    )
  })

  it.each<[string, MfaInformationDto]>([
    ['only an authenticator app', { authApp: fakeAuthAppSet(), sms: { $type: 'notEnabled' } }],
    ['only SMS', { authApp: { $type: 'notEnabled' }, sms }],
  ])(
    'renders the add backup method action when provided and the user has %s',
    (_, mfaInformation) => {
      render(
        <UserAuthenticationDetails
          currentUser={userWith(mfaInformation)}
          actions={{ addBackupMfa: '/portal/user/me/add-mfa/totp' }}
        />,
      )

      expect(
        screen.getByRole('link', { name: 'Add another authentication method' }),
      ).toHaveAttribute('href', '/portal/user/me/add-mfa/totp')
    },
  )

  it('does not render the add backup method action when not provided', () => {
    render(
      <UserAuthenticationDetails
        currentUser={userWith({ authApp: fakeAuthAppSet(), sms: { $type: 'notEnabled' } })}
      />,
    )

    expect(
      screen.queryByRole('link', { name: 'Add another authentication method' }),
    ).not.toBeInTheDocument()
  })

  it('does not render the add backup method action when both methods are configured', () => {
    render(
      <UserAuthenticationDetails
        currentUser={user}
        actions={{ addBackupMfa: '/portal/user/me/add-mfa/totp' }}
      />,
    )

    expect(
      screen.queryByRole('link', { name: 'Add another authentication method' }),
    ).not.toBeInTheDocument()
  })
})
