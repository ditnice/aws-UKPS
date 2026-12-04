import { notFound } from 'next/navigation'

import { parsePositiveInteger } from '@/lib/valueParsing'

type PageParams = {
  id: string
  userId: string
}

type TypedPageProps = {
  organisationId: number
  userId: number
}

export const parseTypedProps = ({ id, userId: userIdParam }: PageParams): TypedPageProps => {
  return {
    organisationId: parsePositiveInteger(id) ?? notFound(),
    userId: parsePositiveInteger(userIdParam) ?? notFound(),
  }
}

export const buildConfirmResetUsersMfaHref = ({ organisationId, userId }: TypedPageProps) =>
  `/portal/organisations/${organisationId}/users/${userId}/mfa-reset`
