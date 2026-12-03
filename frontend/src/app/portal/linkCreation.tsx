import type { UserOrganisationContext } from './_lib/userOrganisationContext'

export const createLinks = (me: UserOrganisationContext | undefined) => {
  if (!me) return []

  return [
    ...(me.userRole === 'Super' ? [{ href: '/portal/worklist', label: 'Worklist' }] : []),
    {
      href: `/portal/organisations/${me.organisationId}/records`,
      label: 'View and manage records',
    },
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
