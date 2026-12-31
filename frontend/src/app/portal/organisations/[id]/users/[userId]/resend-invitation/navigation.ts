import { notFound } from 'next/navigation'

import { parsePositiveInteger } from '@/lib/valueParsing'

export type PageParams = {
  id: string
  userId: string
}

type TypedPageProps = {
  organisationId: number
  userId: number
}

export const parseTypedProps = ({ id, userId }: PageParams): TypedPageProps => ({
  organisationId: parsePositiveInteger(id) ?? notFound(),
  userId: parsePositiveInteger(userId) ?? notFound(),
})

export const buildResendInvitationHref = ({ organisationId, userId }: TypedPageProps) =>
  `/portal/organisations/${organisationId}/users/${userId}/resend-invitation`
