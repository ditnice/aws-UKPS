import { expect, test } from '../fixtures/test'
import { allRoles, forRoles } from '../helpers/roles'

test(
  'portal dashboard has no automatically detectable violations',
  { tag: forRoles(allRoles) },
  async ({ checkAccessibility, page, organisationId, userRole }) => {
    await page.goto('/portal')
    await expect(page).toHaveURL(
      userRole === 'Super' ? '/portal/worklist' : `/portal/organisations/${organisationId}/records`,
    )

    await checkAccessibility()
  },
)
