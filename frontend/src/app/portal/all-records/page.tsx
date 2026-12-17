import { getUsersMe, OrganisationType } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { PageHeader } from '@/components/PageHeader/PageHeader'

import { LandingPageAlerts } from '../_components/LandingPageAlerts'
import { TableAndFiltersGrid } from '../components/_components/TableAndFiltersGrid'
import { NotPermitted } from '../organisations/[id]/_components/NotPermitted'
import { parseRecordAction } from '../organisations/[id]/records/_lib/recordActionAlert'

import { AllRecordsFetch } from './_components/AllRecordsFetch'
import AllRecordsFilters from './_components/AllRecordsFilters'
import { AllRecordsResultsSummary } from './_components/AllRecordsResultsSummary'
import AllRecordsTable from './_components/AllRecordsTable'
import { parseQueryFromSearchParams, AllRecordsSearchParams } from './_lib/allRecordsQuery'

type AllRecordsPageProps = {
  searchParams: Promise<AllRecordsSearchParams>
}

const AllRecordsPage = async ({ searchParams }: AllRecordsPageProps) => {
  const params = await searchParams
  const query = parseQueryFromSearchParams(params)
  const recordAction = parseRecordAction(params)

  const apiClient = await createServerApiClient()
  const { data: currentUser, error: currentUserError } = await getUsersMe({ client: apiClient })

  if (currentUserError || !currentUser) {
    return (
      <section>
        <PageHeader heading="Unable to load current user" />
        <p role="alert">There was a problem retrieving the current user. Please try again later.</p>
      </section>
    )
  }

  if (currentUser.organisationType !== OrganisationType.HORIZON_SCANNING) {
    return <NotPermitted contactChampion={false} />
  }

  return (
    <>
      {await LandingPageAlerts({
        recordAction,
        mfaInformation: currentUser.mfaInformation,
      })}
      <PageHeader heading="View all records" />
      <p className="lead">
        Search and filter records on UK PharmaScan. The table is automatically sorted by the newest
        record first.
      </p>

      <TableAndFiltersGrid
        title="Search and filter records"
        filters={<AllRecordsFilters query={query} />}
        table={
          <AllRecordsFetch query={query}>
            {(data) => (
              <>
                <AllRecordsResultsSummary query={query} data={data} />
                <AllRecordsTable data={data} query={query} />
              </>
            )}
          </AllRecordsFetch>
        }
      />
    </>
  )
}

export default AllRecordsPage
