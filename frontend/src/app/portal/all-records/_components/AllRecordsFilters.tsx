'use client'

import { FilterPanel } from '@nice-digital/nds-filters'

import { FilterOptionsGroup } from '@/app/portal/organisations/[id]/_components/OrganisationFilters'
import { LastUpdatedPeriod } from '@/client/generated'
import { FilterByInput } from '@/components/FilterByInput/FilterByInput'
import { useUpdateSearchParams } from '@/lib/search-and-filter/useUpdateSearchParams'

import { getActiveFilters, AllRecordsQuery } from '../_lib/allRecordsQuery'
import {
  displayStatusLabels,
  lastUpdatedLabels,
  visibleStatuses,
  watchlistLabels,
  watchlistOptions,
} from '../_lib/labels'

import type { SubmitEvent } from 'react'

type AllRecordsFiltersProps = {
  query: AllRecordsQuery
}

const AllRecordsFilters = ({ query }: AllRecordsFiltersProps) => {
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
    key: 'displayStatus' | 'watchlist',
    value: string,
    isSelected: boolean,
  ) => {
    updateParams((params) => {
      const selected = params.getAll(key)
      const next = isSelected
        ? [...new Set([...selected, value])]
        : selected.filter((existing) => existing !== value)
      params.delete(key)
      next.forEach((type) => params.append(key, type))
    })
  }

  const handleLastUpdatedChanged = (period: LastUpdatedPeriod, isSelected: boolean) => {
    updateParams((params) => {
      if (isSelected) {
        params.set('lastUpdated', period)
      } else {
        params.delete('lastUpdated')
      }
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
        hint="Search by indication, generic name, company, or record ID."
        inputProps={{
          placeholder: 'Enter record identifier',
          defaultValue: query.search ?? '',
        }}
      ></FilterByInput>
      <FilterOptionsGroup
        heading="Record status"
        id="record-status-filter"
        options={visibleStatuses}
        labels={displayStatusLabels}
        isSelected={(s) => query.displayStatus?.includes(s) ?? false}
        onChanged={(s, on) => handleMultiChanged('displayStatus', s, on)}
      />
      <FilterOptionsGroup
        heading="Watchlist"
        id="watchlist-filter"
        options={watchlistOptions}
        labels={watchlistLabels}
        isSelected={(option) => query.watchlist?.includes(option) ?? false}
        onChanged={(option, on) => handleMultiChanged('watchlist', option, on)}
      />
      <FilterOptionsGroup
        heading="Last updated"
        id="last-updated-filter"
        options={Object.values(LastUpdatedPeriod)}
        labels={lastUpdatedLabels}
        isSelected={(period) => query.lastUpdated === period}
        onChanged={handleLastUpdatedChanged}
      />
    </FilterPanel>
  )
}

export default AllRecordsFilters
