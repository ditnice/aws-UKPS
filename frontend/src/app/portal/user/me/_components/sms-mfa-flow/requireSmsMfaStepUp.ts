import { redirect } from 'next/navigation'

import { requireStepUp } from '@/lib/auth/step-up/stepUpToken'

import { smsMfaFlowPaths, type SmsMfaFlow } from './flows'

// Only entering the phone number needs the token: sending the code uses it up.
export const requireSmsMfaStepUp = (flow: SmsMfaFlow) =>
  requireStepUp({ returnTo: smsMfaFlowPaths[flow].root })

// The flow's root is where confirm-identity returns to, as the cookie is scoped to it.
export const startSmsMfaFlow = async (flow: SmsMfaFlow) => {
  await requireSmsMfaStepUp(flow)
  redirect(smsMfaFlowPaths[flow].enterPhoneNumber)
}
