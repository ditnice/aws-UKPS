import { getUsersMe, UserRole } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { PageHeader } from '@/components/PageHeader/PageHeader'

import { LandingPageAlerts } from '../_components/LandingPageAlerts'
import { TableAndFiltersGrid } from '../components/_components/TableAndFiltersGrid'
import { NotPermitted } from '../organisations/[id]/_components/NotPermitted'
import { parseRecordAction } from '../organisations/[id]/records/_lib/recordActionAlert'

import { QaDecisionAlert } from './_components/QaDecisionAlert'
import { WorklistFetch } from './_components/WorklistFetch'
import WorklistFilters from './_components/WorklistFilters'
import { WorklistResultsSummary } from './_components/WorklistResultsSummary'
import WorklistTable from './_components/WorklistTable'
import { parseQaDecidedAction } from './_lib/qaDecidedAction'
import { parseQueryFromSearchParams, WorklistSearchParams } from './_lib/worklistQuery'

type QaWorklistPageProps = {
  searchParams: Promise<WorklistSearchParams>
}

const QaWorklistPage = async ({ searchParams }: QaWorklistPageProps) => {
  const params = await searchParams
  const query = parseQueryFromSearchParams(params)
  const action = parseQaDecidedAction(params.action)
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

  if (currentUser.userRole !== UserRole.SUPER) {
    return <NotPermitted contactChampion={false} />
  }

  return (
    <>
      {await LandingPageAlerts({
        recordAction,
        mfaInformation: currentUser.mfaInformation,
      })}
      {action && <QaDecisionAlert action={action} />}
      <PageHeader heading="Quality assurance worklist" />
      <p className="lead">
        Search and filter records pending quality assurance review. The table is automatically
        sorted to show new records first.
      </p>

      <TableAndFiltersGrid
        title="Search and filter records for review"
        filters={<WorklistFilters query={query} />}
        table={
          <WorklistFetch query={query}>
            {(data) => (
              <>
                <WorklistResultsSummary query={query} data={data} />
                <WorklistTable data={data} query={query} />
              </>
            )}
          </WorklistFetch>
        }
      />
    </>
  )
}

export default QaWorklistPage
