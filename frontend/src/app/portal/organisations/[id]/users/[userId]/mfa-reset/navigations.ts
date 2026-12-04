import { notFound } from 'next/navigation'
import { z } from 'zod'

import { positiveIdSchema } from '@/lib/validation/positiveId'

type PageParams = {
  id: string
  userId: string
}

type TypedPageProps = {
  organisationId: number
  userId: number
}

const pageParamsSchema = z
  .object({
    id: z.coerce.number().pipe(positiveIdSchema),
    userId: z.coerce.number().pipe(positiveIdSchema),
  })
  .transform(({ id, userId }): TypedPageProps => ({ organisationId: id, userId }))

export const parseTypedProps = (params: PageParams): TypedPageProps => {
  const result = pageParamsSchema.safeParse(params)
  if (!result.success) {
    notFound()
  }
  return result.data
}

export const buildConfirmResetUsersMfaHref = ({ organisationId, userId }: TypedPageProps) =>
  `/portal/organisations/${organisationId}/users/${userId}/mfa-reset`
