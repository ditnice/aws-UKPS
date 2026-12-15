import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import type { OrganisationRegistrationType } from '@/client/generated'
import { navigationState, router } from '@/test-utils/nextNavigation'
import { fillInput } from '@/test-utils/userInteractions'

import { convertQueryToSearchParams, RegistrationsQuery } from '../_lib/registrationsQuery'

import RegistrationsFilters from './RegistrationsFilters'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

let user: ReturnType<typeof userEvent.setup>

beforeEach(() => {
  user = userEvent.setup()
  navigationState.pathname = '/portal/organisation-registrations'
})

const abpiTypes: OrganisationRegistrationType[] = [
  'TreatmentMedicines',
  'TreatmentMedicinesAndPreventativeVaccines',
]

const query: RegistrationsQuery = {
  search: 'acme',
  status: ['RequestedAccess'],
  organisationType: ['TreatmentMedicines'],
  page: 3,
  pageSize: 25,
  sortBy: 'OrganisationName',
  sortDirection: 'Ascending',
}

// The filters read the current URL, so it must match the query the page would have parsed from it.
function renderFilters(filtersQuery: RegistrationsQuery, organisationTypes = abpiTypes) {
  navigationState.searchParams = convertQueryToSearchParams(filtersQuery)
  return render(<RegistrationsFilters query={filtersQuery} organisationTypes={organisationTypes} />)
}

function lastNavigation() {
  const [href, options] = router.push.mock.lastCall!
  expect(options).toEqual({ scroll: false })
  return new URL(href, 'https://example.test').searchParams
}

const searchBox = () =>
  screen.getByRole('textbox', { name: 'Filter requests by organisation or champion user name' })

describe('RegistrationsFilters', () => {
  it('shows the search box with its placeholder', () => {
    renderFilters({})

    expect(searchBox()).toHaveAttribute('placeholder', 'Enter request identifier')
    expect(searchBox()).toHaveValue('')
  })

  it('offers every organisation status in the record status filter, alphabetically', () => {
    renderFilters({})

    const group = screen.getByRole('group', { name: 'Record status' })
    expect(
      within(group)
        .getAllByRole('checkbox')
        .map((box) => box.closest('label')?.textContent),
    ).toEqual([
      'Active',
      'Approved, pending signature',
      'Rejected',
      'Removed',
      'Requested',
      'Signed, awaiting setup',
    ])
  })

  it('offers only the organisation types the body can see', () => {
    renderFilters({})

    const group = screen.getByRole('group', { name: 'Organisation type' })
    expect(
      within(group)
        .getAllByRole('checkbox')
        .map((box) => box.closest('label')?.textContent),
    ).toEqual(['Treatment medicines', 'Treatment medicines and preventative vaccines'])
  })

  it('reflects the query and counts its active filters', () => {
    renderFilters(query)

    expect(searchBox()).toHaveValue('acme')
    expect(screen.getByRole('checkbox', { name: 'Requested' })).toBeChecked()
    expect(screen.getByRole('checkbox', { name: 'Treatment medicines' })).toBeChecked()
    expect(screen.getByText('Filter (3 active)')).toBeVisible()
  })

  it('adds a status, keeping the other filters and sorting and resetting the page', async () => {
    renderFilters(query)

    await user.click(screen.getByRole('checkbox', { name: 'Rejected' }))

    const params = lastNavigation()
    expect(params.getAll('status')).toEqual(['RequestedAccess', 'Rejected'])
    expect(params.getAll('organisationType')).toEqual(['TreatmentMedicines'])
    expect(params.get('search')).toBe('acme')
    expect(params.get('sortBy')).toBe('OrganisationName')
    expect(params.get('page')).toBe('1')
  })

  it('removes an unchecked organisation type', async () => {
    renderFilters(query)

    await user.click(screen.getByRole('checkbox', { name: 'Treatment medicines' }))

    expect(lastNavigation().getAll('organisationType')).toEqual([])
  })

  it('trims the search text', async () => {
    renderFilters(query)

    await fillInput(user, searchBox(), '  zee & co  ')
    await user.click(screen.getByRole('button', { name: 'Search' }))

    expect(lastNavigation().get('search')).toBe('zee & co')
  })
})
