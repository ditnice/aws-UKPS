import { OrganisationType } from '@/client/generated'

import type { UserOrganisationContext } from './_lib/userOrganisationContext'

export const createLinks = (me: UserOrganisationContext | undefined) => {
  if (!me) return []

  const recordsLink =
    me.organisationType === OrganisationType.HORIZON_SCANNING
      ? { href: '/portal/all-records', label: 'View all records' }
      : {
          href: `/portal/organisations/${me.organisationId}/records`,
          label: 'View and manage records',
        }

  return [
    ...(me.approvalBody
      ? [
          {
            href: '/portal/organisation-registrations',
            label: 'View and manage registration requests',
          },
        ]
      : []),
    ...(me.userRole === 'Super' ? [{ href: '/portal/worklist', label: 'Worklist' }] : []),
    recordsLink,
    ...(me.userRole === 'Standard'
      ? []
      : [
          {
            href: `/portal/organisations/${me.organisationId}`,
            label: 'Manage my organisation',
          },
        ]),
    {
      href: '/portal/user/me',
      label: 'Manage my details',
    },
  ]
}
