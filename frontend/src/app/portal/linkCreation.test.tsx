import { describe, expect, it } from 'vitest'

import { createLinks } from './linkCreation'

import type { UserOrganisationContext } from './_lib/userOrganisationContext'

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

describe('createLinks', () => {
  it('returns no links when there is no user context', () => {
    expect(createLinks(undefined)).toEqual([])
  })

  it('returns all three links for Champion users', () => {
    const links = createLinks(buildContext({ userRole: 'Champion' }))

    expect(links.map((l) => l.href)).toEqual([
      `/portal/organisations/${defaultOrganisationId}/records`,
      `/portal/organisations/${defaultOrganisationId}`,
      '/portal/user/me',
    ])
    expect(links.map((l) => l.label)).toEqual([
      'View and manage records',
      'Manage my organisation',
      'Manage my details',
    ])
  })

  it('adds the "Worklist" link first for Super users', () => {
    const links = createLinks(buildContext({ userRole: 'Super' }))

    expect(links.map((l) => l.href)).toEqual([
      '/portal/worklist',
      `/portal/organisations/${defaultOrganisationId}/records`,
      `/portal/organisations/${defaultOrganisationId}`,
      '/portal/user/me',
    ])
    expect(links.map((l) => l.label)).toEqual([
      'Worklist',
      'View and manage records',
      'Manage my organisation',
      'Manage my details',
    ])
  })

  it.each(['Champion', 'Standard'] as const)(
    'adds the registration requests link first for %s users acting for an approval body',
    (userRole) => {
      const links = createLinks(buildContext({ userRole, approvalBody: 'Jcvi' }))

      expect(links[0]).toEqual({
        href: '/portal/organisation-registrations',
        label: 'View and manage registration requests',
      })
      expect(links).toHaveLength(userRole === 'Standard' ? 3 : 4)
    },
  )

  it('omits the registration requests link for users not acting for an approval body', () => {
    const links = createLinks(buildContext({ userRole: 'Champion' }))

    expect(links.map((l) => l.href)).not.toContain('/portal/organisation-registrations')
  })

  it.each(['Champion', 'Standard'] as const)(
    'omits the "Worklist" link for %s users',
    (userRole) => {
      const links = createLinks(buildContext({ userRole }))

      expect(links.map((l) => l.label)).not.toContain('Worklist')
    },
  )

  it('omits the "Manage my organisation" link for Standard users', () => {
    const links = createLinks(buildContext({ userRole: 'Standard' }))

    expect(links.map((l) => l.href)).toEqual([
      `/portal/organisations/${defaultOrganisationId}/records`,
      '/portal/user/me',
    ])
    expect(links.map((l) => l.label)).not.toContain('Manage my organisation')
  })

  it('replaces "View and manage records" with "View all records" for horizon scanners', () => {
    const links = createLinks(
      buildContext({ userRole: 'Champion', organisationType: 'HorizonScanning' }),
    )

    expect(links.map((l) => l.href)).toEqual([
      '/portal/all-records',
      `/portal/organisations/${defaultOrganisationId}`,
      '/portal/user/me',
    ])
    expect(links.map((l) => l.label)).toEqual([
      'View all records',
      'Manage my organisation',
      'Manage my details',
    ])
  })

  it('keeps the other links of a Standard horizon scanner as for any Standard user', () => {
    const links = createLinks(
      buildContext({ userRole: 'Standard', organisationType: 'HorizonScanning' }),
    )

    expect(links.map((l) => l.label)).toEqual(['View all records', 'Manage my details'])
  })

  it.each(['PharmaCompany', 'Strategic', 'Internal'] as const)(
    'does not offer "View all records" in a %s organisation',
    (organisationType) => {
      const links = createLinks(buildContext({ userRole: 'Champion', organisationType }))

      expect(links.map((l) => l.label)).not.toContain('View all records')
    },
  )

  it('builds hrefs from the organisation id', () => {
    const links = createLinks(buildContext({ organisationId: 999, userRole: 'Champion' }))

    expect(links[0].href).toBe('/portal/organisations/999/records')
    expect(links[1].href).toBe('/portal/organisations/999')
  })
})
