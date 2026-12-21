'use client'

import { FilterPanel } from '@nice-digital/nds-filters'

import { FilterOptionsGroup } from '@/app/portal/organisations/[id]/_components/OrganisationFilters'
import type { OrganisationRegistrationType } from '@/client/generated'
import { FilterByInput } from '@/components/FilterByInput/FilterByInput'
import { useUpdateSearchParams } from '@/lib/search-and-filter/useUpdateSearchParams'

import { scopeLabels, registrationStatusLabels, registrationStatuses } from '../_lib/labels'
import { getActiveFilters, RegistrationsQuery } from '../_lib/registrationsQuery'

import type { SubmitEvent } from 'react'

type RegistrationsFiltersProps = {
  query: RegistrationsQuery
  /** The organisation types the approval body can see. */
  scopes: readonly OrganisationRegistrationType[]
}

const RegistrationsFilters = ({ query, scopes }: RegistrationsFiltersProps) => {
  const activeFilterCount = getActiveFilters(query).length
  const updateParams = useUpdateSearchParams()

  const handleFilterSubmit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()

    const searchValue = new FormData(event.currentTarget).get('search')
    const trimmedSearchValue = typeof searchValue === 'string' ? searchValue.trim() : undefined
    updateParams((params) => {
      if (trimmedSearchValue) {
        params.set('search', trimmedSearchValue)
      } else {
        params.delete('search')
      }
    })
  }

  const handleMultiChanged = (key: 'status' | 'scope', value: string, isSelected: boolean) => {
    updateParams((params) => {
      const selected = params.getAll(key)
      const next = isSelected
        ? [...new Set([...selected, value])]
        : selected.filter((existing) => existing !== value)
      params.delete(key)
      next.forEach((entry) => params.append(key, entry))
    })
  }

  return (
    <FilterPanel
      heading={activeFilterCount ? `Filter (${activeFilterCount} active)` : 'Filter'}
      onSubmit={handleFilterSubmit}
    >
      <FilterByInput
        key={query.search ?? ''}
        label="Filter requests by organisation or champion user name"
        name="search"
        buttonLabel="Search"
        inputProps={{
          placeholder: 'Enter organisation or champion user name',
          defaultValue: query.search ?? '',
        }}
      ></FilterByInput>
      <FilterOptionsGroup
        heading="Registration status"
        id="record-status-filter"
        options={registrationStatuses}
        labels={registrationStatusLabels}
        isSelected={(status) => query.status?.includes(status) ?? false}
        onChanged={(status, isSelected) => handleMultiChanged('status', status, isSelected)}
      />
      <FilterOptionsGroup
        heading="Organisation type"
        id="organisation-type-filter"
        options={scopes}
        labels={scopeLabels}
        isSelected={(type) => query.scope?.includes(type) ?? false}
        onChanged={(type, isSelected) => handleMultiChanged('scope', type, isSelected)}
      />
    </FilterPanel>
  )
}

export default RegistrationsFilters
