import { describe, expect, it } from 'vitest'

import { buildOrganisationHref } from './navigation'

describe('buildOrganisationHref', () => {
  it('builds the organisation href', () => {
    expect(buildOrganisationHref({ organisationId: 12 })).toBe('/portal/organisations/12')
  })
})
