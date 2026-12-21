import { renderToStaticMarkup } from 'react-dom/server'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import PortalDashboard, { dynamic } from './page'

const { mockGetUsersMe, mockCreateServerApiClient, mockRedirect } = vi.hoisted(() => ({
  mockGetUsersMe: vi.fn(),
  mockCreateServerApiClient: vi.fn(),
  mockRedirect: vi.fn(),
}))

vi.mock('@/client/generated', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/client/generated')>()),
  getUsersMe: mockGetUsersMe,
}))

vi.mock('@/client/server-api', () => ({
  createServerApiClient: mockCreateServerApiClient,
}))

vi.mock('next/navigation', () => ({
  redirect: mockRedirect,
}))

vi.mock('@/components/Placeholder/ErrorState', () => ({
  ErrorState: ({ children }: { children: React.ReactNode }) => (
    <div data-testid="error-state">{children}</div>
  ),
}))

const fakeClient = { name: 'server-api-client' }
const errorMessage = 'Unable to load the data for the current user.'

describe('PortalDashboard', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    mockCreateServerApiClient.mockResolvedValue(fakeClient)
  })

  const render = async (searchParams: { action?: string } = {}) =>
    renderToStaticMarkup(await PortalDashboard({ searchParams: Promise.resolve(searchParams) }))

  it('is rendered dynamically on every request', () => {
    expect(dynamic).toBe('force-dynamic')
  })

  describe('when the current user loads successfully', () => {
    it("redirects to the records page of the user's organisation", async () => {
      mockGetUsersMe.mockResolvedValue({ data: { organisationId: 123 }, error: undefined })

      await render()

      expect(mockRedirect).toHaveBeenCalledTimes(1)
      expect(mockRedirect).toHaveBeenCalledWith('/portal/organisations/123/records')
    })

    it('keeps a records banner action', async () => {
      mockGetUsersMe.mockResolvedValue({ data: { organisationId: 123 }, error: undefined })

      await render({ action: 'mfa-setup-complete' })

      expect(mockRedirect).toHaveBeenCalledWith(
        '/portal/organisations/123/records?action=mfa-setup-complete',
      )
    })

    it('drops an unknown action', async () => {
      mockGetUsersMe.mockResolvedValue({ data: { organisationId: 123 }, error: undefined })

      await render({ action: 'unknown' })

      expect(mockRedirect).toHaveBeenCalledWith('/portal/organisations/123/records')
    })

    it('redirects a super user to the QA worklist', async () => {
      mockGetUsersMe.mockResolvedValue({
        data: { organisationId: 123, userRole: 'Super' },
        error: undefined,
      })

      await render()

      expect(mockRedirect).toHaveBeenCalledTimes(1)
      expect(mockRedirect).toHaveBeenCalledWith('/portal/worklist')
    })

    it('keeps a records banner action for a super user on the worklist landing page', async () => {
      mockGetUsersMe.mockResolvedValue({
        data: { organisationId: 123, userRole: 'Super' },
        error: undefined,
      })

      await render({ action: 'mfa-setup-complete' })

      expect(mockRedirect).toHaveBeenCalledWith('/portal/worklist?action=mfa-setup-complete')
    })

    it.each(['Champion', 'Standard'])(
      'redirects a %s user in a horizon scanning organisation to all records',
      async (userRole) => {
        mockGetUsersMe.mockResolvedValue({
          data: { organisationId: 123, userRole, organisationType: 'HorizonScanning' },
          error: undefined,
        })

        await render()

        expect(mockRedirect).toHaveBeenCalledTimes(1)
        expect(mockRedirect).toHaveBeenCalledWith('/portal/all-records')
      },
    )

    it('keeps a records banner action for a horizon scanner on the all records landing page', async () => {
      mockGetUsersMe.mockResolvedValue({
        data: { organisationId: 123, userRole: 'Standard', organisationType: 'HorizonScanning' },
        error: undefined,
      })

      await render({ action: 'mfa-setup-complete' })

      expect(mockRedirect).toHaveBeenCalledWith('/portal/all-records?action=mfa-setup-complete')
    })

    it.each(['PharmaCompany', 'Strategic', 'Internal'])(
      'redirects a user in a %s organisation to the records page of their organisation',
      async (organisationType) => {
        mockGetUsersMe.mockResolvedValue({
          data: { organisationId: 123, userRole: 'Champion', organisationType },
          error: undefined,
        })

        await render()

        expect(mockRedirect).toHaveBeenCalledWith('/portal/organisations/123/records')
      },
    )

    it.each(['Champion', 'Standard'])(
      'redirects a %s user to the records page of their organisation',
      async (userRole) => {
        mockGetUsersMe.mockResolvedValue({
          data: { organisationId: 123, userRole },
          error: undefined,
        })

        await render()

        expect(mockRedirect).toHaveBeenCalledWith('/portal/organisations/123/records')
      },
    )
  })

  describe('when the current user cannot be loaded', () => {
    it('renders the error state when there is no data', async () => {
      mockGetUsersMe.mockResolvedValue({ data: undefined, error: undefined })

      const html = await render()

      expect(html).toContain('data-testid="error-state"')
      expect(html).toContain(errorMessage)
      expect(mockRedirect).not.toHaveBeenCalled()
    })

    it('renders the error state when the API returns an error', async () => {
      mockGetUsersMe.mockResolvedValue({ data: undefined, error: { status: 500 } })

      const html = await render()

      expect(html).toContain(errorMessage)
      expect(mockRedirect).not.toHaveBeenCalled()
    })

    it('renders the error state when both data and an error are present', async () => {
      mockGetUsersMe.mockResolvedValue({
        data: { organisationId: 123 },
        error: { status: 500 },
      })

      const html = await render()

      expect(html).toContain(errorMessage)
      expect(mockRedirect).not.toHaveBeenCalled()
    })

    it('renders the error state when the API returns a null body', async () => {
      mockGetUsersMe.mockResolvedValue({ data: null, error: undefined })

      const html = await render()

      expect(html).toContain(errorMessage)
      expect(mockRedirect).not.toHaveBeenCalled()
    })
  })
})
