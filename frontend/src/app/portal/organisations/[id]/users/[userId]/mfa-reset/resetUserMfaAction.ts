'use server'

import { revalidatePath } from 'next/cache'
import { redirect, RedirectType } from 'next/navigation'
import { z } from 'zod'

import { resetUserMfa } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { positiveIdSchema } from '@/lib/validation/positiveId'

import { buildViewUserDetailsHref } from '../details/navigation'

const argsSchema = z.object({
  organisationId: positiveIdSchema,
  userId: positiveIdSchema,
})

type ResetUserMfaActionArgs = z.infer<typeof argsSchema>

export type ResetUserMfaActionResult = { status: 'error' }

export const resetUserMfaAction = async (
  args: ResetUserMfaActionArgs,
): Promise<ResetUserMfaActionResult> => {
  const parsed = argsSchema.safeParse(args)
  if (!parsed.success) {
    return { status: 'error' }
  }
  const { organisationId, userId } = parsed.data

  const { data, error } = await resetUserMfa({
    client: await createServerApiClient(),
    path: { userId },
  })

  if (error || !data) {
    return { status: 'error' }
  }

  revalidatePath(buildViewUserDetailsHref({ organisationId, userId }))

  redirect(
    buildViewUserDetailsHref({
      organisationId,
      userId,
      mfaReset: data.recoveryEmailSent ? 'emailSent' : 'emailNotSent',
    }),
    RedirectType.replace,
  )
}
