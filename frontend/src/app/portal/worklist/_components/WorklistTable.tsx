import Link from 'next/link'

import { ApplicationTableWithPagination } from '@/app/portal/organisations/[id]/_components/ApplicationTable'
import { PaginatedResponseDtoOfQaWorklistItemDto, QaWorklistItemDto } from '@/client/generated'
import { Tag } from '@/components/Tag/Tag'

import { qaRecordTypeLabels, qaRecordTypeTagColours, worklistTableHeaders } from '../_lib/labels'
import { convertQueryToSearchParams, WorklistQuery } from '../_lib/worklistQuery'

type WorklistTableProps = {
  data: PaginatedResponseDtoOfQaWorklistItemDto
  query: WorklistQuery
}

const formatSubmittedDate = (submittedToQaAt: QaWorklistItemDto['submittedToQaAt']) =>
  new Intl.DateTimeFormat('en-GB').format(new Date(submittedToQaAt))

const WorklistTable = ({ data, query }: WorklistTableProps) => (
  <ApplicationTableWithPagination
    captionName="Quality assurance worklist"
    result={data}
    getItemKey={(item) => item.id}
    headers={worklistTableHeaders}
    query={query}
    queryToSearchParams={convertQueryToSearchParams}
    fallbackText="No records found"
    getData={(key, item) => {
      switch (key) {
        case 'id':
          return <>{item.id}</>
        case 'organisation':
          return <>{item.organisationName}</>
        case 'generic-names':
          return <>{item.genericNames.join(', ')}</>
        case 'submitted-to-qa':
          return <>{formatSubmittedDate(item.submittedToQaAt)}</>
        case 'record-type':
          return (
            <Tag colour={qaRecordTypeTagColours[item.qaRecordType]}>
              {qaRecordTypeLabels[item.qaRecordType]}
            </Tag>
          )
        case 'actions':
          return (
            <Link href={`/portal/worklist/${item.id}/review`}>
              Review<span className="visually-hidden"> record {item.id}</span>
            </Link>
          )
      }
    }}
  />
)

export default WorklistTable
