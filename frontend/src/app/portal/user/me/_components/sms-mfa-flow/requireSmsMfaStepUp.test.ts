import { describe, expect, it, vi } from 'vitest'

import { requireStepUp } from '@/lib/auth/step-up/stepUpToken'
import { redirect } from '@/test-utils/nextNavigation'

import { smsMfaFlowPaths } from './flows'
import { requireSmsMfaStepUp, startSmsMfaFlow } from './requireSmsMfaStepUp'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))
vi.mock('@/lib/auth/step-up/stepUpToken', () => ({ requireStepUp: vi.fn() }))

describe.each(['update', 'add'] as const)('the %s flow', (flow) => {
  const { root, enterPhoneNumber } = smsMfaFlowPaths[flow]

  it('requires step-up scoped to the flow root', async () => {
    await requireSmsMfaStepUp(flow)

    expect(requireStepUp).toHaveBeenCalledExactlyOnceWith({ returnTo: root })
  })

  it('starts at the phone number once step-up is done', async () => {
    await expect(startSmsMfaFlow(flow)).rejects.toThrow()

    expect(requireStepUp).toHaveBeenCalledExactlyOnceWith({ returnTo: root })
    expect(redirect).toHaveBeenCalledExactlyOnceWith(enterPhoneNumber)
  })

  it('does not start without step-up', async () => {
    const redirected = new Error('redirected')
    vi.mocked(requireStepUp).mockRejectedValueOnce(redirected)

    await expect(startSmsMfaFlow(flow)).rejects.toThrow(redirected)

    expect(redirect).not.toHaveBeenCalled()
  })
})

describe('smsMfaFlowPaths', () => {
  it('nests every step under the root, so they all receive the step-up cookie', () => {
    for (const { root, ...steps } of Object.values(smsMfaFlowPaths)) {
      for (const step of Object.values(steps)) {
        expect(step.startsWith(`${root}/`)).toBe(true)
      }
    }
  })
})
