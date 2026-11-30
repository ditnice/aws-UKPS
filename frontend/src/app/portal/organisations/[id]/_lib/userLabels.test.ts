import { describe, expect, it } from 'vitest'

import { filterableRoles, filterableStatuses, roleLabels, statusLabels } from './userLabels'

describe('userLabels', () => {
  it('lists filterable statuses in alphabetical order of their labels', () => {
    expect(filterableStatuses.map((status) => statusLabels[status])).toEqual([
      'Active',
      'Deactivated',
      'Inactive',
      'Pending',
      'Removed',
      'Requested',
    ])
  })

  it('lists filterable roles in alphabetical order of their labels', () => {
    expect(filterableRoles.map((role) => roleLabels[role])).toEqual([
      'Champion user',
      'Standard user',
    ])
  })
})
