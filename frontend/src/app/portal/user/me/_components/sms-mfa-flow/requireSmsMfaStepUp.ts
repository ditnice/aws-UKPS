import { redirect } from 'next/navigation'

import { requireStepUp } from '@/lib/auth/step-up/stepUpToken'

import { smsMfaFlowPaths, type SmsMfaFlow } from './flows'

// Every step needs the token: it is kept until the code is verified.
export const requireSmsMfaStepUp = (flow: SmsMfaFlow) =>
  requireStepUp({ returnTo: smsMfaFlowPaths[flow].root })

// The flow's root is where confirm-identity returns to, as the cookie is scoped to it.
export const startSmsMfaFlow = async (flow: SmsMfaFlow) => {
  await requireSmsMfaStepUp(flow)
  redirect(smsMfaFlowPaths[flow].enterPhoneNumber)
}
