import { render, screen } from '@testing-library/react'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { getUserDetailsWithinOrganisation, getUsersMe } from '@/client/generated/sdk.gen'
import {
  type CurrentUserInformationDto,
  PharmaceuticalEntity,
  type UserInformationDto,
} from '@/client/generated/types.gen'
import { unknownMfaInformation } from '@/test-utils/mfaInformation'
import { notFound, notFoundError } from '@/test-utils/nextNavigation'

import RemoveUser from './page'

vi.mock('@/client/generated/sdk.gen', () => ({
  getUserDetailsWithinOrganisation: vi.fn(),
  getUsersMe: vi.fn(),
}))

vi.mock('@/client/server-api', () => ({
  createServerApiClient: vi.fn(() => Promise.resolve({})),
}))

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

vi.mock('./RemoveUserControls', () => ({
  default: ({ organisationId, userId }: { organisationId: number; userId: number }) => (
    <button
      data-testid="remove-user-controls"
      data-organisation-id={organisationId}
      data-user-id={userId}
    />
  ),
}))

const user: UserInformationDto = {
  userId: 4,
  fullName: 'Julie Brooks',
  workTelephone: '01234 567890',
  workEmail: 'julie.brooks@example.com',
  organisationMembershipId: 9,
  organisationId: 2,
  organisationName: 'Example Pharma',
  organisationType: 'PharmaCompany',
  userRole: 'Standard',
  status: 'Active',
  allowedPharmaceuticalEntity: PharmaceuticalEntity.BOTH,
  actions: [],
}

const currentUser: CurrentUserInformationDto = {
  ...user,
  mfaInformation: unknownMfaInformation,
  hasMultipleOrganisations: false,
}

function mockResponse() {
  vi.mocked(getUserDetailsWithinOrganisation).mockResolvedValue({
    data: user,
    error: undefined,
  })
}

function mockErrorResponse(status: number) {
  vi.mocked(getUserDetailsWithinOrganisation).mockResolvedValue({
    data: undefined,
    error: { status },
    response: new Response(null, { status }),
  })
}

const params = Promise.resolve({ id: '2', userId: '4' })

beforeEach(() => {
  vi.mocked(getUsersMe).mockResolvedValue({
    data: { ...currentUser, userId: 1, userRole: 'Super' },
    error: undefined,
  })
  mockResponse()
})

// Direct invocation tests orchestration, not Next.js routing or hydration.
describe('RemoveUser (direct invocation)', () => {
  it("requests the selected user's details within the organisation", async () => {
    render(await RemoveUser({ params }))

    expect(vi.mocked(getUserDetailsWithinOrganisation).mock.calls[0][0]).toMatchObject({
      path: { userId: 4, organisationId: 2 },
    })
  })

  it('renders a back link to the selected user', async () => {
    render(await RemoveUser({ params }))

    expect(screen.getByRole('link', { name: 'Back' }).getAttribute('href')).toBe(
      '/portal/organisations/2/manage-user-access/4',
    )
  })

  it('explains the removal and its effect on records', async () => {
    render(await RemoveUser({ params }))

    expect(
      screen.getByText(
        'You are about to permanently remove julie.brooks@example.com from UK PharmaScan and all organisations they belong to.',
      ),
    ).toBeInTheDocument()
    expect(
      screen.getByText(
        'This will permanently remove their personal information from UK PharmaScan. Any records created by them will not be affected.',
      ),
    ).toBeInTheDocument()
  })

  it('passes the organisation and user IDs to the controls', async () => {
    render(await RemoveUser({ params }))

    expect(screen.getByTestId('remove-user-controls').getAttribute('data-organisation-id')).toBe(
      '2',
    )
    expect(screen.getByTestId('remove-user-controls').getAttribute('data-user-id')).toBe('4')
  })

  it('calls notFound when the user is not a member of the organisation', async () => {
    mockErrorResponse(404)

    await expect(RemoveUser({ params })).rejects.toBe(notFoundError)

    expect(notFound).toHaveBeenCalled()
  })

  it.each(['Standard', 'Champion'] as const)('rejects a %s caller', async (userRole) => {
    vi.mocked(getUsersMe).mockResolvedValue({
      data: { ...currentUser, userRole },
      error: undefined,
    })

    await expect(RemoveUser({ params })).rejects.toBe(notFoundError)

    expect(getUserDetailsWithinOrganisation).not.toHaveBeenCalled()
  })

  it('renders an error when the current user cannot be retrieved', async () => {
    vi.mocked(getUsersMe).mockResolvedValue({ data: undefined, error: { status: 500 } })

    render(await RemoveUser({ params }))

    expect(screen.getByRole('heading', { name: 'Unable to load current user' })).toBeVisible()
    expect(notFound).not.toHaveBeenCalled()
  })

  it('calls notFound for an already-removed user', async () => {
    vi.mocked(getUserDetailsWithinOrganisation).mockResolvedValue({
      data: { ...user, status: 'Removed' },
      error: undefined,
    })

    await expect(RemoveUser({ params })).rejects.toBe(notFoundError)
  })

  it('rejects direct removal navigation for a non-removable state', async () => {
    vi.mocked(getUserDetailsWithinOrganisation).mockResolvedValue({
      data: { ...user, status: 'RequestedAccess' },
      error: undefined,
    })
    await expect(RemoveUser({ params })).rejects.toBe(notFoundError)
  })

  it('rejects self-removal', async () => {
    vi.mocked(getUsersMe).mockResolvedValue({
      data: { ...currentUser, userRole: 'Super' },
      error: undefined,
    })
    await expect(RemoveUser({ params })).rejects.toBe(notFoundError)
  })

  it('uses the parsed user ID in the back link', async () => {
    render(await RemoveUser({ params: Promise.resolve({ id: '02', userId: '004' }) }))

    expect(screen.getByRole('link', { name: 'Back' }).getAttribute('href')).toBe(
      '/portal/organisations/2/manage-user-access/4',
    )
  })

  it('renders an error when the user cannot be retrieved', async () => {
    mockErrorResponse(500)

    render(await RemoveUser({ params }))

    expect(screen.getByRole('alert').textContent).toBe(
      'There was a problem retrieving the user. Please try again later.',
    )
    expect(screen.queryByTestId('remove-user-controls')).toBeNull()
    expect(screen.getByRole('link', { name: 'Back' }).getAttribute('href')).toBe(
      '/portal/organisations/2/manage-user-access/4',
    )
  })
})
