import { render, screen } from '@testing-library/react'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { getUserDetailsWithinOrganisation } from '@/client/generated'
import { fakeUserInformationDto } from '@/client/generated/@faker-js/faker.gen'
import type { UserInformationDto } from '@/client/generated/types.gen'
import { createServerApiClient } from '@/client/server-api'
import { notFoundError } from '@/test-utils/nextNavigation'

import { buildOrganisationHref } from '../../../navigation'

import ResendInvitationPage from './page'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))
vi.mock('@/client/generated', () => ({ getUserDetailsWithinOrganisation: vi.fn() }))
vi.mock('@/client/server-api', () => ({ createServerApiClient: vi.fn() }))
vi.mock('./resendInvitationAction', () => ({ resendInvitationAction: vi.fn() }))

type GetUserResult = Awaited<ReturnType<typeof getUserDetailsWithinOrganisation>>

const apiClient = {} as Awaited<ReturnType<typeof createServerApiClient>>
const user: UserInformationDto = {
  ...fakeUserInformationDto(),
  status: 'AwaitingSetup',
  actions: ['ResendInvitation'],
}

const mockUser = (result: Partial<GetUserResult>) =>
  vi.mocked(getUserDetailsWithinOrganisation).mockResolvedValue(result as GetUserResult)

const renderPage = async (params = { id: '12', userId: '34' }) =>
  render(await ResendInvitationPage({ params: Promise.resolve(params) }))

beforeEach(() => {
  vi.mocked(createServerApiClient).mockResolvedValue(apiClient)
  mockUser({ data: user, response: new Response() })
})

describe('ResendInvitationPage', () => {
  it('asks to confirm resending to the user', async () => {
    await renderPage()

    expect(getUserDetailsWithinOrganisation).toHaveBeenCalledExactlyOnceWith({
      client: apiClient,
      path: { organisationId: 12, userId: 34 },
    })
    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Resend invitation')
    expect(screen.getByText(user.workEmail)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Resend invitation' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Back' })).toHaveAttribute(
      'href',
      buildOrganisationHref({ organisationId: 12 }),
    )
  })

  it('throws not found when the invitation cannot be resent', async () => {
    mockUser({ data: { ...user, status: 'Active', actions: ['EditUserRole'] } })

    await expect(renderPage()).rejects.toThrow(notFoundError)
  })

  it('throws not found when the user does not exist', async () => {
    mockUser({ error: {}, response: new Response(null, { status: 404 }) })

    await expect(renderPage()).rejects.toThrow(notFoundError)
  })

  it('throws not found for invalid params without calling the API', async () => {
    await expect(renderPage({ id: 'abc', userId: '34' })).rejects.toThrow(notFoundError)
    expect(getUserDetailsWithinOrganisation).not.toHaveBeenCalled()
  })

  it('renders an error state when the user cannot be retrieved', async () => {
    mockUser({ error: {}, response: new Response(null, { status: 500 }) })

    await renderPage()

    expect(screen.getByRole('alert')).toHaveTextContent('An error occurred')
    expect(screen.queryByRole('button', { name: 'Resend invitation' })).toBeNull()
  })
})
