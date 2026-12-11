'use server'

import { redirect, RedirectType, unstable_rethrow } from 'next/navigation'

import { resendVerificationEmail } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'

import { userTargetArgsSchema } from '../boundActionArgs'
import { buildUpdateUserDetailsHref } from '../navigation'

export const resendWorkEmailVerification = async (
  organisationId: unknown,
  userId: unknown,
  _prevState: unknown,
  _formData: FormData,
): Promise<void> => {
  const parsedArgs = userTargetArgsSchema.safeParse({ organisationId, userId })
  if (!parsedArgs.success) {
    throw new Error('Invalid resend verification email arguments')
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
      redirect(onSuccess, RedirectType.replace)
    }

    redirect(onError, RedirectType.replace)
  } catch (error) {
    unstable_rethrow(error)
    redirect(onError, RedirectType.replace)
  }
}
