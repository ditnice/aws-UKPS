'use server'

import { redirect } from 'next/navigation'

import { buildMfaResetRequestedHref } from '../reset-requested/navigation'

import { sendMfaResetRequest } from './sendMfaResetRequest'

export const requestMfaResetAction = async (): Promise<{ error: string }> => {
  const { error } = await sendMfaResetRequest()
  if (error) return { error }

  redirect(buildMfaResetRequestedHref())
}
