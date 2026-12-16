import { afterEach, describe, expect, it, vi } from 'vitest'

import { MfaMethod } from '@/client/generated'

import { navigateOnSuccessfulAuth } from './navigateOnSuccessfulAuth'
import { buildSelectOrganisationHref } from './routing'

const mocks = vi.hoisted(() => ({
  setNoPrimaryMfaFlagCookieAction: vi.fn(),
  setMfaMethodUsedCookieAction: vi.fn(),
}))

vi.mock('./setNoPrimaryMfaFlagCookieAction', () => ({
  setNoPrimaryMfaFlagCookieAction: mocks.setNoPrimaryMfaFlagCookieAction,
}))

vi.mock('./setMfaMethodUsedCookieAction', () => ({
  setMfaMethodUsedCookieAction: mocks.setMfaMethodUsedCookieAction,
}))

afterEach(() => {
  vi.clearAllMocks()
  vi.restoreAllMocks()
  vi.unstubAllGlobals()
})

describe('navigateOnSuccessfulAuth', () => {
  it('sets the MFA method used cookie and then navigates to the select organisation page', async () => {
    const replace = vi.fn()
    vi.stubGlobal('location', { replace })

    await navigateOnSuccessfulAuth({ returnTo: '/portal', mfaMethodUsed: undefined })

    expect(mocks.setMfaMethodUsedCookieAction).toHaveBeenCalledOnce()
    expect(replace).toHaveBeenCalledWith(buildSelectOrganisationHref('/portal'))
    expect(mocks.setMfaMethodUsedCookieAction.mock.invocationCallOrder[0]).toBeLessThan(
      replace.mock.invocationCallOrder[0],
    )
  })

  it('sets the no primary MFA flag cookie before navigating', async () => {
    const replace = vi.fn()
    vi.stubGlobal('location', { replace })

    await navigateOnSuccessfulAuth({ returnTo: '/portal', mfaMethodUsed: undefined })

    expect(mocks.setNoPrimaryMfaFlagCookieAction).toHaveBeenCalledOnce()
    expect(mocks.setNoPrimaryMfaFlagCookieAction.mock.invocationCallOrder[0]).toBeLessThan(
      replace.mock.invocationCallOrder[0],
    )
  })

  it('navigates even when setting the no primary MFA flag cookie fails, without rejecting', async () => {
    const replace = vi.fn()
    vi.stubGlobal('location', { replace })
    vi.spyOn(console, 'error').mockImplementation(() => undefined)
    mocks.setNoPrimaryMfaFlagCookieAction.mockRejectedValueOnce(new Error('network'))

    await expect(
      navigateOnSuccessfulAuth({ returnTo: '/portal', mfaMethodUsed: undefined }),
    ).resolves.toBeUndefined()

    expect(replace).toHaveBeenCalledWith(buildSelectOrganisationHref('/portal'))
  })

  it('passes the MFA method used to the MFA method used cookie action', async () => {
    vi.stubGlobal('location', { replace: vi.fn() })

    await navigateOnSuccessfulAuth({ returnTo: '/portal', mfaMethodUsed: MfaMethod.SMS })

    expect(mocks.setMfaMethodUsedCookieAction).toHaveBeenCalledWith({
      mfaMethodUsed: MfaMethod.SMS,
    })
  })

  it('navigates even when setting the MFA method used cookie fails', async () => {
    const replace = vi.fn()
    vi.stubGlobal('location', { replace })
    vi.spyOn(console, 'error').mockImplementation(() => undefined)
    mocks.setMfaMethodUsedCookieAction.mockRejectedValueOnce(new Error('network'))

    await expect(
      navigateOnSuccessfulAuth({ returnTo: '/portal', mfaMethodUsed: MfaMethod.SMS }),
    ).resolves.toBeUndefined()

    expect(replace).toHaveBeenCalledWith(buildSelectOrganisationHref('/portal'))
  })
})
