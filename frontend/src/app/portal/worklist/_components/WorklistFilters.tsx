'use client'

import { usePathname, useRouter } from 'next/navigation'

import { FilterPanel } from '@nice-digital/nds-filters'

import { FilterOptionsGroup } from '@/app/portal/organisations/[id]/_components/OrganisationFilters'
import { QaRecordType } from '@/client/generated'
import { FilterByInput } from '@/components/FilterByInput/FilterByInput'

import { qaRecordTypeLabels } from '../_lib/labels'
import { convertQueryToSearchParams, getActiveFilters, WorklistQuery } from '../_lib/worklistQuery'

import type { SubmitEvent } from 'react'

type WorklistFiltersProps = {
  query: WorklistQuery
}

const WorklistFilters = ({ query }: WorklistFiltersProps) => {
  const router = useRouter()
  const pathname = usePathname()
  const activeFilterCount = getActiveFilters(query).length

  const handleUpdatedQuery = (updatedQuery: WorklistQuery) => {
    const queryParams = convertQueryToSearchParams({ ...updatedQuery, page: 1 })
    router.push(`${pathname}?${queryParams.toString()}`, { scroll: false })
  }

  const handleFilterSubmit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()

    const searchValue = new FormData(event.currentTarget).get('search')
    const trimmedSearchValue = typeof searchValue === 'string' ? searchValue.trim() : undefined
    handleUpdatedQuery({ ...query, search: trimmedSearchValue })
  }

  const handleRecordTypeChanged = (recordType: QaRecordType, isSelected: boolean) => {
    const selected = query.qaRecordType ?? []
    handleUpdatedQuery({
      ...query,
      qaRecordType: isSelected
        ? [...new Set([...selected, recordType])]
        : selected.filter((existing) => existing !== recordType),
    })
  }

  return (
    <FilterPanel
      heading={activeFilterCount ? `Filter (${activeFilterCount} active)` : 'Filter'}
      onSubmit={handleFilterSubmit}
    >
      <FilterByInput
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
