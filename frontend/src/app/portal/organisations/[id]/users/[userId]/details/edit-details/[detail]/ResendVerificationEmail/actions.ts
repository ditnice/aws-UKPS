'use server'

import { redirect, unstable_rethrow } from 'next/navigation'

import { resendVerificationEmail } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { errorMessages } from '@/lib/form/errorMessages'

import { userTargetArgsSchema } from '../boundActionArgs'
import { buildUpdateUserDetailsHref } from '../navigation'

export type ResendVerificationState =
  { status: 'idle' } | { status: 'success' } | { status: 'error'; message: string }

export const resendWorkEmailVerification = async (
  organisationId: unknown,
  userId: unknown,
  _prevState: unknown,
  _formData: FormData,
): Promise<ResendVerificationState> => {
  const parsedArgs = userTargetArgsSchema.safeParse({ organisationId, userId })
  if (!parsedArgs.success) {
    return { status: 'error', message: errorMessages.genericWithRetry }
  }
  const args = parsedArgs.data

  const onSuccess = buildUpdateUserDetailsHref({
    ...args,
    detail: 'email',
    verificationLinkResent: true,
  })
  const onError = buildUpdateUserDetailsHref({
    ...args,
    detail: 'email',
    error: true,
  })

  try {
    const { response } = await resendVerificationEmail({
      path: { userId: args.userId },
      client: await createServerApiClient(),
    })

    if (response?.ok) {
      redirect(onSuccess)
    }

    redirect(onError)
  } catch (error) {
    unstable_rethrow(error)
    redirect(onError)
  }
}
