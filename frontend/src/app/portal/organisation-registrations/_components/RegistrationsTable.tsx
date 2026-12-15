import Link from 'next/link'

import { ApplicationTableWithPagination } from '@/app/portal/organisations/[id]/_components/ApplicationTable'
import { statusTagColours } from '@/app/portal/organisations/[id]/_lib/userLabels'
import { PaginatedResponseDtoOfOrganisationRegistrationListItemDto } from '@/client/generated'
import { BreakableEmail } from '@/components/BreakableEmail/BreakableEmail'
import { Tag } from '@/components/Tag/Tag'

import {
  organisationTypeLabels,
  registrationsTableHeaders,
  registrationStatusLabels,
} from '../_lib/labels'
import { convertQueryToSearchParams, RegistrationsQuery } from '../_lib/registrationsQuery'

type RegistrationsTableProps = {
  data: PaginatedResponseDtoOfOrganisationRegistrationListItemDto
  query: RegistrationsQuery
}

const formatSubmittedAt = (submittedAt: string) =>
  new Intl.DateTimeFormat('en-GB').format(new Date(submittedAt))

const RegistrationsTable = ({ data, query }: RegistrationsTableProps) => (
  <ApplicationTableWithPagination
    captionName="Organisation registration requests"
    result={data}
    getItemKey={(item) => item.id}
    headers={registrationsTableHeaders}
    query={query}
    queryToSearchParams={convertQueryToSearchParams}
    fallbackText="No registration requests found"
    getData={(key, item) => {
      switch (key) {
        case 'email':
          return <BreakableEmail email={item.championEmail} />
        case 'champion':
          return <>{item.championFullName}</>
        case 'organisation':
          return <>{item.organisationName}</>
        case 'organisation-type':
          return <>{organisationTypeLabels[item.scope]}</>
        case 'registration-requested':
          return <>{formatSubmittedAt(item.submittedAt)}</>
        case 'status':
          return (
            <Tag colour={statusTagColours[item.status]}>
              {registrationStatusLabels[item.status]}
            </Tag>
          )
        case 'action':
          return item.canManage ? (
            <Link href={`/portal/organisation-registrations/${item.id}`}>
              Manage<span className="visually-hidden"> {item.organisationName}</span>
            </Link>
          ) : (
            <>Not applicable</>
          )
      }
    }}
  />
)

export default RegistrationsTable
