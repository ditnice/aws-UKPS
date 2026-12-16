import { render, screen } from '@testing-library/react'
import { expect, it, vi } from 'vitest'

import { requireStepUp } from '@/lib/auth/step-up/stepUpToken'

import { buildChangePasswordHref } from './navigations'
import ChangePassword from './page'

vi.mock('@/lib/auth/step-up/stepUpToken', () => ({ requireStepUp: vi.fn() }))
vi.mock('./_components/ChangePasswordForm', () => ({ ChangePasswordForm: () => <form /> }))

it('requires step-up', async () => {
  const redirected = new Error('redirected')
  vi.mocked(requireStepUp).mockRejectedValueOnce(redirected)

  await expect(ChangePassword()).rejects.toThrow(redirected)

  const returnTo = buildChangePasswordHref()
  expect(requireStepUp).toHaveBeenCalledExactlyOnceWith({ returnTo })
})

it('renders the heading', async () => {
  render(await ChangePassword())

  expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Change your password')
})
