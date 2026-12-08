import Link from 'next/link'

import {
  PaginatedResponseDtoOfRecordListItemDto,
  RecordDisplayStatus,
  RecordListItemDto,
  RecordType,
} from '@/client/generated'
import { Tag } from '@/components/Tag/Tag'
import { taskListHref } from '@/lib/dynamic-form/links'

import { ApplicationTableWithPagination } from '../_components/ApplicationTable'

import { buildRecordHref } from './[recordId]/_lib/recordLinks'
import {
  organisationRecordsTableHeaders,
  recordActionLabels,
  recordStatusLabels,
  recordStatusTagColours,
} from './labels'
import { convertQueryToSearchParams, RecordsQuery } from './recordsQuery'

type RecordsTableProps = {
  organisationId: number
  data: PaginatedResponseDtoOfRecordListItemDto
  query: RecordsQuery
  canManageRecords: boolean
}
function renderNextUpdate(nextUpdateDue: RecordListItemDto['nextUpdateDue']) {
  if (!nextUpdateDue) {
    return 'Not applicable'
  }

  const dueDate = new Date(nextUpdateDue)
  if (dueDate < new Date()) {
    return <Tag colour="red">Overdue</Tag>
  }

  return new Intl.DateTimeFormat('en-GB').format(dueDate)
}

const RecordsTable = async ({
  organisationId,
  data: records,
  query,
  canManageRecords,
}: RecordsTableProps) => {
  return (
    <>
      <ApplicationTableWithPagination
        captionName="Organisation Records"
        result={records}
        getItemKey={(x) => x.id}
        headers={organisationRecordsTableHeaders}
        query={query}
        queryToSearchParams={convertQueryToSearchParams}
        fallbackText="No records found for this organisation"
        getData={(key, data) => {
          switch (key) {
            case 'id':
              return <>{data.id}</>
            case 'record-status':
              return (
                <Tag colour={recordStatusTagColours[data.displayStatus]}>
                  {recordStatusLabels[data.displayStatus]}
                </Tag>
              )
            case 'company-code':
              return <>{data.companyCode}</>
            case 'next-update':
              return <>{renderNextUpdate(data.nextUpdateDue)}</>
            case 'records-title':
              return <>{data.title}</>
            case 'actions': {
              const href =
                canManageRecords &&
                data.displayStatus === RecordDisplayStatus.DRAFT &&
                // TODO: Remove the Medicine check once vaccine forms exist. The task list currently only supports medicines.
                data.recordType === RecordType.MEDICINE
                  ? taskListHref(data.id)
                  : buildRecordHref(organisationId, data.id, data.recordType)

              return (
                <Link href={href}>
                  {canManageRecords ? recordActionLabels[data.displayStatus] : 'View'}
                  <span className="visually-hidden"> record {data.id}</span>
                </Link>
              )
            }
          }
        }}
      />
    </>
  )
}

export default RecordsTable
