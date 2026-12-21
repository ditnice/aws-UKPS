import { getOrganisationRegistrationScopes } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { PageWidth } from '@/components/Layout/PageWidth/PageWidth'
import { PageHeader } from '@/components/PageHeader/PageHeader'
import { ErrorState } from '@/components/Placeholder/ErrorState'

import { TableAndFiltersGrid } from '../components/_components/TableAndFiltersGrid'
import { NotPermitted } from '../organisations/[id]/_components/NotPermitted'

import { ConfirmationAlert } from './[id]/change-type/_components/ConfirmationAlert'
import { RegistrationsFetch } from './_components/RegistrationsFetch'
import RegistrationsFilters from './_components/RegistrationsFilters'
import { RegistrationsResultsSummary } from './_components/RegistrationsResultsSummary'
import RegistrationsTable from './_components/RegistrationsTable'
import { parseOrganisationChangeAction } from './_lib/organisationChangeTypeAction'
import { parseQueryFromSearchParams, RegistrationsSearchParams } from './_lib/registrationsQuery'

type OrganisationRegistrationsPageProps = {
  searchParams: Promise<RegistrationsSearchParams>
}

const OrganisationRegistrationsPage = async ({
  searchParams,
}: OrganisationRegistrationsPageProps) => {
  const params = await searchParams
  const query = parseQueryFromSearchParams(params)
  const action = parseOrganisationChangeAction(params.action)

  const {
    data: organisationTypes,
    error,
    response,
  } = await getOrganisationRegistrationScopes({ client: await createServerApiClient() })

  // Only members acting for an approval body can review registrations.
  if (response?.status === 403) {
    return <NotPermitted contactChampion={false} />
  }

  if (!organisationTypes || error) {
    return (
      <ErrorState>
        There was a problem retrieving the registration requests. Please try again later.
      </ErrorState>
    )
  }

  return (
    <PageWidth width="three-quarters">
      {action && <ConfirmationAlert action={action} />}
      <PageHeader heading="Organisation registration requests" />
      <p className="lead">
        Manage the organisations that have requested to register for UK PharmaScan.
      </p>

      <TableAndFiltersGrid
        title="Search and filter registration requests"
        filters={<RegistrationsFilters query={query} organisationTypes={organisationTypes} />}
        table={
          <RegistrationsFetch query={query}>
            {(data) => (
              <>
                <RegistrationsResultsSummary query={query} data={data} />
                <RegistrationsTable data={data} query={query} />
              </>
            )}
          </RegistrationsFetch>
        }
      />
    </PageWidth>
  )
}

export default OrganisationRegistrationsPage
