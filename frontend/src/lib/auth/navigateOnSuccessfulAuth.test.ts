import { afterEach, describe, expect, it, vi } from 'vitest'

import { navigateOnSuccessfulAuth } from './navigateOnSuccessfulAuth'
import { buildSelectOrganisationHref } from './routing'

const mocks = vi.hoisted(() => ({
  setNoPrimaryMfaFlagCookieAction: vi.fn(),
}))

vi.mock('./setNoPrimaryMfaFlagCookieAction', () => ({
  setNoPrimaryMfaFlagCookieAction: mocks.setNoPrimaryMfaFlagCookieAction,
}))

afterEach(() => {
  vi.restoreAllMocks()
  vi.unstubAllGlobals()
})

describe('navigateOnSuccessfulAuth', () => {
  it('navigates even when setting the flag cookie fails, without rejecting', async () => {
    const replace = vi.fn()
    vi.stubGlobal('location', { replace })
    vi.spyOn(console, 'error').mockImplementation(() => undefined)
    mocks.setNoPrimaryMfaFlagCookieAction.mockRejectedValueOnce(new Error('network'))

    await expect(navigateOnSuccessfulAuth('/portal')).resolves.toBeUndefined()

    expect(replace).toHaveBeenCalledWith(buildSelectOrganisationHref('/portal'))
  })
})
