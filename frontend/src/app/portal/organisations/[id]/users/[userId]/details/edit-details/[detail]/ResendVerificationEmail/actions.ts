'use server'

import { redirect, unstable_rethrow } from 'next/navigation'

import { resendVerificationEmail } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'

import { buildUpdateUserDetailsHref } from '../navigation'

export type ResendVerificationState =
  { status: 'idle' } | { status: 'success' } | { status: 'error'; message: string }

export const resendWorkEmailVerification = async (
  organisationId: number,
  userId: number,
  _prevState: unknown,
  _formData: FormData,
): Promise<ResendVerificationState> => {
  const onSuccess = buildUpdateUserDetailsHref({
    organisationId,
    userId,
    detail: 'email',
    verificationLinkResent: true,
  })
  const onError = buildUpdateUserDetailsHref({
    organisationId,
    userId,
    detail: 'email',
    error: true,
  })

  try {
    const { response } = await resendVerificationEmail({
      path: { userId },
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
