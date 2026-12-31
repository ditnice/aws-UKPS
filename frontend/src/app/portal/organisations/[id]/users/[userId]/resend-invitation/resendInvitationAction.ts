'use server'

import { redirect, RedirectType } from 'next/navigation'
import { z } from 'zod'

import { resendOnboardingEmail } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { positiveIdSchema } from '@/lib/validation/positiveId'

import { buildUserActionHref } from '../../../_lib/userActionAlert'

const argsSchema = z.object({
  organisationId: positiveIdSchema,
  userId: positiveIdSchema,
})

type ResendInvitationActionArgs = z.infer<typeof argsSchema>

export type ResendInvitationActionResult = {
  status: 'setupNotPending' | 'emailNotSent' | 'unknownOutcome' | 'error'
}

export const resendInvitationAction = async (
  args: ResendInvitationActionArgs,
): Promise<ResendInvitationActionResult> => {
  const parsed = argsSchema.safeParse(args)
  if (!parsed.success) {
    return { status: 'error' }
  }
  const { organisationId, userId } = parsed.data

  const { response } = await resendOnboardingEmail({
    client: await createServerApiClient(),
    path: { organisationId, userId },
  })

  if (response?.ok) {
    redirect(
      buildUserActionHref(organisationId, { action: 'invited', userId }),
      RedirectType.replace,
    )
  }

  // The API client redirects on organisation mismatch conflicts, so only this one gets here.
  if (response?.status === 409) {
    return { status: 'setupNotPending' }
  }

  if (response?.status === 503) {
    return { status: 'emailNotSent' }
  }

  // The backend may have replaced the setup link or sent the email before failing.
  if (!response || response.status >= 500) {
    return { status: 'unknownOutcome' }
  }

  return { status: 'error' }
}
