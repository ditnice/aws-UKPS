import { z } from 'zod'

import { errorMessages } from '@/lib/form/errorMessages'

export const securityCodeSchema = z
  .string()
  .transform((value) => value.replace(/[\s-]/g, ''))
  .pipe(
    z
      .string()
      .min(1, { error: errorMessages.securityCodeRequired, abort: true })
      .regex(/^\d{6}$/, errorMessages.securityCodeFormat),
  )
