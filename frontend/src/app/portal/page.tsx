import { redirect } from 'next/navigation'

import { getUsersMe, OrganisationType } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { ErrorState } from '@/components/Placeholder/ErrorState'

import {
  buildRecordActionHref,
  parseRecordAction,
  type RecordActionSearchParams,
} from './organisations/[id]/records/_lib/recordActionAlert'

export const dynamic = 'force-dynamic'

type PortalDashboardProps = {
  searchParams: Promise<RecordActionSearchParams>
}

export default async function PortalDashboard({ searchParams }: PortalDashboardProps) {
  const action = parseRecordAction(await searchParams)
  const { data: me, error } = await getUsersMe({ client: await createServerApiClient() })

  if (!me || error) {
    return <ErrorState>Unable to load the data for the current user.</ErrorState>
  }

  if (action) {
    if (me.userRole === 'Super') {
      return redirect(`/portal/worklist?action=${action}`)
    }

    if (me.organisationType === OrganisationType.HORIZON_SCANNING) {
      return redirect(`/portal/all-records?action=${action}`)
    }

    return redirect(buildRecordActionHref(me.organisationId, action))
  }

  if (me.userRole === 'Super') {
    return redirect('/portal/worklist')
  }

  if (me.organisationType === OrganisationType.HORIZON_SCANNING) {
    return redirect('/portal/all-records')
  }

  return redirect(`/portal/organisations/${me.organisationId}/records`)
}
