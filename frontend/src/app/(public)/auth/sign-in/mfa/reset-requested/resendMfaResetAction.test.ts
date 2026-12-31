import { expect, it, vi } from 'vitest'

import { errorMessages } from '@/lib/form/errorMessages'
import { redirect } from '@/test-utils/nextNavigation'

import { sendMfaResetRequest } from '../_components/sendMfaResetRequest'

import { resendMfaResetAction } from './resendMfaResetAction'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))
vi.mock('../_components/sendMfaResetRequest', () => ({ sendMfaResetRequest: vi.fn() }))

it.each([
  ['success', {}],
  ['an error', { error: errorMessages.mfaResetRequestFailed }],
])('returns %s without redirecting', async (_, result) => {
  vi.mocked(sendMfaResetRequest).mockResolvedValue(result)

  await expect(resendMfaResetAction()).resolves.toEqual(result)
  expect(redirect).not.toHaveBeenCalled()
})
