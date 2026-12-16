import { cleanup, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { getUserDetailsWithinOrganisation } from '@/client/generated'
import { fakeUserInformationDto } from '@/client/generated/@faker-js/faker.gen'
import { createServerApiClient } from '@/client/server-api'
import { requireStepUp } from '@/lib/auth/step-up/stepUpToken'
import { notFoundError } from '@/test-utils/nextNavigation'

import { buildConfirmResetUsersMfaHref } from './navigations'
import ConfirmResetUsersMfaPage from './page'

import type { ReactElement, ReactNode } from 'react'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

vi.mock('@/client/generated', () => ({
  getUserDetailsWithinOrganisation: vi.fn(),
  resetUserMfa: vi.fn(),
}))

vi.mock('@/client/server-api', () => ({
  createServerApiClient: vi.fn(),
}))

vi.mock('@/lib/auth/step-up/stepUpToken', () => ({ requireStepUp: vi.fn() }))

type GetUserResult = Awaited<ReturnType<typeof getUserDetailsWithinOrganisation>>

const apiClient = {} as Awaited<ReturnType<typeof createServerApiClient>>
const user = fakeUserInformationDto()

const mockUser = (result: Partial<GetUserResult>) =>
  vi.mocked(getUserDetailsWithinOrganisation).mockResolvedValue(result as GetUserResult)

const isElement = (node: ReactNode): node is ReactElement<Record<string, unknown>> =>
  typeof node === 'object' && node !== null && 'type' in node

const resolveAsyncChildren = async (node: ReactNode): Promise<ReactNode> => {
  if (Array.isArray(node)) return Promise.all(node.map(resolveAsyncChildren))
  if (!isElement(node)) return node
  if (typeof node.type === 'function' && node.type.constructor.name === 'AsyncFunction') {
    const asyncComponent = node.type as (props: unknown) => Promise<ReactNode>
    return resolveAsyncChildren(await asyncComponent(node.props))
  }
  const children = node.props.children as ReactNode
  if (children === undefined) return node
  return { ...node, props: { ...node.props, children: await resolveAsyncChildren(children) } }
}

const renderPage = async (params = { id: '12', userId: '34' }) => {
  const page = await ConfirmResetUsersMfaPage({ params: Promise.resolve(params) })
  render(await resolveAsyncChildren(page))
}

beforeEach(() => {
  vi.mocked(createServerApiClient).mockResolvedValue(apiClient)
  mockUser({ data: user, error: undefined, response: new Response() })
})

afterEach(cleanup)

describe('ConfirmResetUsersMfaPage', () => {
  it('requests the user within the organisation', async () => {
    await renderPage()

    expect(getUserDetailsWithinOrganisation).toHaveBeenCalledExactlyOnceWith({
      path: { organisationId: 12, userId: 34 },
      client: apiClient,
    })
  })

  it('requires step-up before requesting the user', async () => {
    const redirected = new Error('redirected')
    vi.mocked(requireStepUp).mockRejectedValue(redirected)

    await expect(renderPage()).rejects.toThrow(redirected)

    expect(requireStepUp).toHaveBeenCalledExactlyOnceWith({
      returnTo: buildConfirmResetUsersMfaHref({ organisationId: 12, userId: 34 }),
    })
    expect(getUserDetailsWithinOrganisation).not.toHaveBeenCalled()
  })

  it('renders the heading', async () => {
    await renderPage()

    expect(screen.getByRole('heading', { level: 1 }).textContent).toBe('Reset authenticator')
  })

  it("shows the user's work email", async () => {
    await renderPage()

    expect(screen.getByText(user.workEmail).tagName).toBe('STRONG')
  })

  it('renders the reset button and cancel link', async () => {
    await renderPage()

    expect(screen.getByRole('button', { name: 'Reset authenticator' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Cancel' })).toBeInTheDocument()
  })

  it('links back to the user details page', async () => {
    await renderPage()

    expect(screen.getByRole('link', { name: 'Back' })).toHaveAttribute(
      'href',
      '/portal/organisations/12/users/34/details',
    )
  })

  it('throws not found for invalid params without calling the API', async () => {
    await expect(renderPage({ id: 'abc', userId: '34' })).rejects.toThrow(notFoundError)
    expect(getUserDetailsWithinOrganisation).not.toHaveBeenCalled()
  })

  it('throws not found when the API cannot find the user', async () => {
    mockUser({ data: undefined, error: {}, response: new Response(null, { status: 404 }) })

    await expect(renderPage()).rejects.toThrow(notFoundError)
  })

  it.each([
    ['the API returns an error', { data: undefined, error: {} }],
    ['the API returns no user', { data: undefined, error: undefined }],
  ])('renders an error state when %s', async (_, result) => {
    mockUser({ ...result, response: new Response(null, { status: 500 }) })

    await renderPage()

    expect(screen.getByRole('alert').textContent).toBe(
      'An error occurred when trying to retrieve the user.',
    )
    expect(screen.queryByRole('button', { name: 'Reset authenticator' })).toBeNull()
  })
})
