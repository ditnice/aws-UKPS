'use client'

import { FilterPanel } from '@nice-digital/nds-filters'

import { FilterOptionsGroup } from '@/app/portal/organisations/[id]/_components/OrganisationFilters'
import { QaRecordType } from '@/client/generated'
import { FilterByInput } from '@/components/FilterByInput/FilterByInput'
import { useUpdateSearchParams } from '@/lib/search-and-filter/useUpdateSearchParams'

import { qaRecordTypeLabels } from '../_lib/labels'
import { getActiveFilters, WorklistQuery } from '../_lib/worklistQuery'

import type { SubmitEvent } from 'react'

type WorklistFiltersProps = {
  query: WorklistQuery
}

const WorklistFilters = ({ query }: WorklistFiltersProps) => {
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

  const handleRecordTypeChanged = (recordType: QaRecordType, isSelected: boolean) => {
    updateParams((params) => {
      const selected = params.getAll('qaRecordType')
      const next = isSelected
        ? [...new Set([...selected, recordType])]
        : selected.filter((existing) => existing !== recordType)
      params.delete('qaRecordType')
      next.forEach((type) => params.append('qaRecordType', type))
    })
  }

  return (
    <FilterPanel
      heading={activeFilterCount ? `Filter (${activeFilterCount} active)` : 'Filter'}
      onSubmit={handleFilterSubmit}
    >
      <FilterByInput
        key={query.search ?? ''}
        label="Search records"
        name="search"
        buttonLabel="Search"
        hint="Search by record ID, organisation, or generic names."
        inputProps={{
          placeholder: 'Enter record identifier',
          defaultValue: query.search ?? '',
        }}
      ></FilterByInput>
      <FilterOptionsGroup
        heading="Record type"
        id="record-type-filter"
        options={Object.values(QaRecordType)}
        labels={qaRecordTypeLabels}
        isSelected={(recordType) => query.qaRecordType?.includes(recordType) ?? false}
        onChanged={handleRecordTypeChanged}
      />
    </FilterPanel>
  )
}

export default WorklistFilters
