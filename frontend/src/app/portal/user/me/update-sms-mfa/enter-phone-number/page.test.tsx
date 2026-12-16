import { render, screen } from '@testing-library/react'
import { expect, it, vi } from 'vitest'

import { requireStepUp } from '@/lib/auth/step-up/stepUpToken'

import { buildUpdateUserSmsMfaLink } from '../navigate'

import EnterPhoneNumber from './page'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))
vi.mock('@/lib/auth/step-up/stepUpToken', () => ({ requireStepUp: vi.fn() }))
vi.mock('../../_components/sms-mfa-flow/startSmsMfaUpdateAction', () => ({
  startSmsMfaUpdateAction: vi.fn(),
}))

it('requires step-up', async () => {
  const redirected = new Error('redirected')
  vi.mocked(requireStepUp).mockRejectedValueOnce(redirected)

  await expect(EnterPhoneNumber()).rejects.toThrow(redirected)

  expect(requireStepUp).toHaveBeenCalledExactlyOnceWith({ returnTo: buildUpdateUserSmsMfaLink() })
})

it('renders the form and the caution alert', async () => {
  render(await EnterPhoneNumber())

  expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Change phone number')
  expect(
    screen.getByRole('heading', { name: 'This will replace how you get your sign-in codes' }),
  ).toBeVisible()
})
