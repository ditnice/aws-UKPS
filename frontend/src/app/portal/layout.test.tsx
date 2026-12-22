import { renderToStaticMarkup } from 'react-dom/server'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import PortalLayout, { dynamic, metadata } from './layout'

import type { UserOrganisationContext } from './_lib/userOrganisationContext'

const { mockGetUserOrganisationContext, applicationLayoutSpy } = vi.hoisted(() => ({
  mockGetUserOrganisationContext: vi.fn(),
  applicationLayoutSpy: vi.fn(),
}))

vi.mock('./_lib/userOrganisationContext', () => ({
  getUserOrganisationContext: mockGetUserOrganisationContext,
}))

vi.mock('@/styles/global.scss', () => ({}))

vi.mock('@/styles/fonts', () => ({
  inter: { variable: 'inter-variable' },
  lora: { variable: 'lora-variable' },
}))

vi.mock('@/components/Layout/ApplicationLayout', () => ({
  ApplicationLayout: (props: { children: React.ReactNode; headerExtension: React.ReactNode }) => {
    applicationLayoutSpy(props)
    return (
      <div data-testid="application-layout">
        <div data-testid="header-extension">{props.headerExtension}</div>
        {props.children}
      </div>
    )
  },
}))

vi.mock('@/components/Layout/Header/OrganisationSwitcher/OrganisationSwitcher', () => ({
  OrganisationSwitcher: ({ organisationName }: { organisationName: string }) => (
    <div data-testid="organisation-switcher">{organisationName}</div>
  ),
}))

const defaultOrganisationId = 123

const buildContext = (
  overrides: Partial<UserOrganisationContext> = {},
): UserOrganisationContext => ({
  organisationId: defaultOrganisationId,
  organisationName: 'Acme Pharma',
  userRole: 'Super',
  organisationType: 'PharmaCompany',
  hasMultipleOrganisations: false,
  ...overrides,
})

describe('dynamic', () => {
  it('forces every portal route to render dynamically', () => {
    expect(dynamic).toBe('force-dynamic')
  })
})

describe('metadata', () => {
  it('exposes the portal title and description', () => {
    expect(metadata).toEqual({
      description: 'An essential first step to market access for medicines.',
      title: 'UK PharmaScan Portal',
    })
  })
})

describe('PortalLayout', () => {
  beforeEach(() => {
    vi.clearAllMocks()
  })

  const render = async (children: React.ReactNode = <p>page content</p>) =>
    renderToStaticMarkup(await PortalLayout({ children }))

  it('renders html with lang="en" and both font variable classes', async () => {
    mockGetUserOrganisationContext.mockResolvedValue(buildContext())

    const html = await render()

    expect(html).toMatch(/^<html/)
    expect(html).toContain('lang="en"')
    expect(html).toContain('class="inter-variable lora-variable"')
  })

  it('renders children inside the ApplicationLayout within the body', async () => {
    mockGetUserOrganisationContext.mockResolvedValue(buildContext())

    const html = await render(<p>page content</p>)

    expect(html).toContain('<body><div data-testid="application-layout">')
    expect(html).toContain('<p>page content</p>')
  })

  it('hides the footer logos in the portal', async () => {
    mockGetUserOrganisationContext.mockResolvedValue(buildContext())

    await render()

    expect(applicationLayoutSpy.mock.calls[0][0].showFooterLogos).toBe(false)
  })

  it('makes every page three-quarters width for a Horizon Scanning organisation', async () => {
    mockGetUserOrganisationContext.mockResolvedValue(
      buildContext({ organisationType: 'HorizonScanning' }),
    )

    await render()

    expect(applicationLayoutSpy.mock.calls[0][0].pageWidth).toBe('three-quarters')
  })

  it('leaves the page width alone for other organisation types', async () => {
    mockGetUserOrganisationContext.mockResolvedValue(
      buildContext({ organisationType: 'PharmaCompany' }),
    )

    await render()

    expect(applicationLayoutSpy.mock.calls[0][0].pageWidth).toBeUndefined()
  })

  it('leaves the page width alone when there is no user context', async () => {
    mockGetUserOrganisationContext.mockResolvedValue(undefined)

    await render()

    expect(applicationLayoutSpy.mock.calls[0][0].pageWidth).toBeUndefined()
  })

  it('passes links derived from the user context to ApplicationLayout', async () => {
    mockGetUserOrganisationContext.mockResolvedValue(buildContext({ userRole: 'Super' }))

    await render()

    const { links } = applicationLayoutSpy.mock.calls[0][0]
    expect(links.map((l: { href: string }) => l.href)).toEqual([
      '/portal/worklist',
      `/portal/organisations/${defaultOrganisationId}/records`,
      `/portal/organisations/${defaultOrganisationId}`,
      '/portal/user/me',
    ])
  })

  it('shows the OrganisationSwitcher when the user has multiple organisations', async () => {
    mockGetUserOrganisationContext.mockResolvedValue(
      buildContext({ hasMultipleOrganisations: true, organisationName: 'Acme Pharma' }),
    )

    const html = await render()

    expect(html).toContain('data-testid="organisation-switcher"')
    expect(html).toContain('Acme Pharma')
  })

  it('does not show the OrganisationSwitcher for a single organisation', async () => {
    mockGetUserOrganisationContext.mockResolvedValue(
      buildContext({ hasMultipleOrganisations: false }),
    )

    const html = await render()

    expect(html).not.toContain('organisation-switcher')
  })

  it('renders without links or a switcher when there is no user context', async () => {
    mockGetUserOrganisationContext.mockResolvedValue(undefined)

    const html = await render()

    expect(applicationLayoutSpy.mock.calls[0][0].links).toEqual([])
    expect(html).not.toContain('organisation-switcher')
    expect(html).toContain('<p>page content</p>')
  })

  it('fetches the user organisation context once per render', async () => {
    mockGetUserOrganisationContext.mockResolvedValue(buildContext())

    await render()

    expect(mockGetUserOrganisationContext).toHaveBeenCalledTimes(1)
  })
})
