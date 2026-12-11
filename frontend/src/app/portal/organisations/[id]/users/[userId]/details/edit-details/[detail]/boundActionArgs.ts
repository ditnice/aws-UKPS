import { z } from 'zod'

import { positiveIdSchema } from '@/lib/validation/positiveId'

export const userTargetArgsSchema = z.object({
  organisationId: positiveIdSchema,
  userId: positiveIdSchema,
})

export const editUserDetailArgsSchema = userTargetArgsSchema.extend({
  viewingCurrentUser: z.boolean(),
})
