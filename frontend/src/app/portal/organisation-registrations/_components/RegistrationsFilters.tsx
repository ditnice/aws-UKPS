'use client'

import { FilterPanel } from '@nice-digital/nds-filters'

import { FilterOptionsGroup } from '@/app/portal/organisations/[id]/_components/OrganisationFilters'
import type { OrganisationRegistrationType } from '@/client/generated'
import { FilterByInput } from '@/components/FilterByInput/FilterByInput'
import { useUpdateSearchParams } from '@/lib/search-and-filter/useUpdateSearchParams'

import {
  organisationTypeLabels,
  registrationStatusLabels,
  registrationStatuses,
} from '../_lib/labels'
import { getActiveFilters, RegistrationsQuery } from '../_lib/registrationsQuery'

import type { SubmitEvent } from 'react'

type RegistrationsFiltersProps = {
  query: RegistrationsQuery
  /** The organisation types the approval body can see. */
  organisationTypes: readonly OrganisationRegistrationType[]
}

const RegistrationsFilters = ({ query, organisationTypes }: RegistrationsFiltersProps) => {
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

  const handleMultiChanged = (
    key: 'status' | 'organisationType',
    value: string,
    isSelected: boolean,
  ) => {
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
          placeholder: 'Enter request identifier',
          defaultValue: query.search ?? '',
        }}
      ></FilterByInput>
      <FilterOptionsGroup
        heading="Record status"
        id="record-status-filter"
        options={registrationStatuses}
        labels={registrationStatusLabels}
        isSelected={(status) => query.status?.includes(status) ?? false}
        onChanged={(status, isSelected) => handleMultiChanged('status', status, isSelected)}
      />
      <FilterOptionsGroup
        heading="Organisation type"
        id="organisation-type-filter"
        options={organisationTypes}
        labels={organisationTypeLabels}
        isSelected={(type) => query.organisationType?.includes(type) ?? false}
        onChanged={(type, isSelected) => handleMultiChanged('organisationType', type, isSelected)}
      />
    </FilterPanel>
  )
}

export default RegistrationsFilters
