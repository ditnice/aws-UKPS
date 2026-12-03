import { redirect } from 'next/navigation'
import 'server-only'

import { hasStepUpToken } from '@/lib/auth/step-up/stepUpToken'

import { buildConfirmIdentityHref } from './navigation'

export const requireStepUp = async (returnTo: string): Promise<void> => {
  if (!(await hasStepUpToken())) {
    redirect(buildConfirmIdentityHref({ returnTo }))
  }
}
