import clsx from 'clsx'
import Link from 'next/link'

import { ApplicationTableWithPagination } from '@/app/portal/organisations/[id]/_components/ApplicationTable'
import {
  recordStatusLabels,
  recordStatusTagColours,
} from '@/app/portal/organisations/[id]/records/labels'
import { AllRecordsItemDto, PaginatedResponseDtoOfAllRecordsItemDto } from '@/client/generated'
import { ShowMore } from '@/components/ShowMore/ShowMore'
import { Tag } from '@/components/Tag/Tag'
import { estimatedDateSuffix, formatDateAnswer } from '@/lib/dynamic-form/answerDisplay'

import { AllRecordsQuery, convertQueryToSearchParams } from '../_lib/allRecordsQuery'
import { allRecordsTableHeaders } from '../_lib/labels'

import styles from './AllRecordsTable.module.scss'
import WatchlistButton from './WatchlistButton'

type AllRecordsTableProps = {
  data: PaginatedResponseDtoOfAllRecordsItemDto
  query: AllRecordsQuery
}

const formatLastUpdated = (lastUpdatedAt: AllRecordsItemDto['lastUpdatedAt']) =>
  new Intl.DateTimeFormat('en-GB').format(new Date(lastUpdatedAt))

// The licence question takes a quarter, a month or a day, so it is shown as the record form shows it.
const formatLicenceDate = (ukLicenceDate: AllRecordsItemDto['ukLicenceDate']) =>
  ukLicenceDate ? formatDateAnswer(ukLicenceDate, 'PrecisionDate') : ''

const AllRecordsTable = ({ data, query }: AllRecordsTableProps) => (
  <ApplicationTableWithPagination
    captionName="View all records"
    result={data}
    getItemKey={(item) => item.id}
    headers={allRecordsTableHeaders}
    query={query}
    queryToSearchParams={convertQueryToSearchParams}
    fallbackText="No records found"
    getData={(key, item) => {
      switch (key) {
        case 'id':
          // TODO(URP-777): the record page this links to does not exist yet.
          return <Link href={`/portal/all-records/${item.id}`}>{item.id}</Link>
        case 'company':
          return <span>{item.organisationName}</span>
        case 'indication':
          return (
            <ShowMore visuallyHiddenText={`indication for record ${item.id}`}>
              <span className={clsx(styles.wrap, styles.indication)}>{item.indication}</span>
            </ShowMore>
          )
        case 'generic-names':
          return <span>{item.genericNames.join(', ')}</span>
        case 'uk-licence-date': {
          const text = formatLicenceDate(item.ukLicenceDate)
          const isEstimated = text.endsWith(estimatedDateSuffix)
          const date = isEstimated ? text.slice(0, -estimatedDateSuffix.length) : text
          return (
            <>
              <span className={styles.nowrap}>{date}</span>
              {isEstimated && estimatedDateSuffix}
            </>
          )
        }
        case 'last-updated':
          return <span className={styles.nowrap}>{formatLastUpdated(item.lastUpdatedAt)}</span>
        case 'status':
          return (
            <span className={styles.nowrap}>
              <Tag colour={recordStatusTagColours[item.displayStatus]}>
                {recordStatusLabels[item.displayStatus]}
              </Tag>
            </span>
          )
        case 'actions':
          // TODO(URP-778): the timeline page does not exist yet, so this 404s for now.
          return (
            <ul className={styles.actions}>
              <li>
                <WatchlistButton recordId={item.id} isOnWatchlist={item.isOnWatchlist} />
              </li>
              <li>
                <Link href={`/portal/all-records/${item.id}/timeline`}>
                  View timeline<span className="visually-hidden"> for record {item.id}</span>
                </Link>
              </li>
              {item.contactEmail && (
                <li>
                  <a href={`mailto:${item.contactEmail}`}>
                    Email<span className="visually-hidden"> contact for record {item.id}</span>
                  </a>
                </li>
              )}
            </ul>
          )
      }
    }}
  />
)

export default AllRecordsTable
