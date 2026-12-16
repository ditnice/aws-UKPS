import { render, screen } from '@testing-library/react'
import { expect, it, vi } from 'vitest'

import { requireStepUp } from '@/lib/auth/step-up/stepUpToken'

import { addBackupSmsMfaHref } from '../../navigate'

import EnterPhoneNumber from './page'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))
vi.mock('@/lib/auth/step-up/stepUpToken', () => ({ requireStepUp: vi.fn() }))
vi.mock('../../../_components/sms-mfa-flow/startSmsMfaUpdateAction', () => ({
  startSmsMfaUpdateAction: vi.fn(),
}))

it('requires step-up', async () => {
  const redirected = new Error('redirected')
  vi.mocked(requireStepUp).mockRejectedValueOnce(redirected)

  await expect(EnterPhoneNumber()).rejects.toThrow(redirected)

  expect(requireStepUp).toHaveBeenCalledExactlyOnceWith({ returnTo: addBackupSmsMfaHref })
})

it('renders the form', async () => {
  render(await EnterPhoneNumber())

  expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Enter your phone number')
})
