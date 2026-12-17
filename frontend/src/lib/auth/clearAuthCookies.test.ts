import { expect, it, vi } from 'vitest'

import { clearAuthCookies } from './clearAuthCookies'

const mocks = vi.hoisted(() => ({ cookieDelete: vi.fn() }))

vi.mock('server-only', () => ({}))
vi.mock('next/headers', () => ({
  cookies: async () => ({ delete: mocks.cookieDelete }),
}))

it('deletes each auth cookie on the path it was set with', async () => {
  await clearAuthCookies()

  expect(mocks.cookieDelete.mock.calls).toEqual([
    [{ name: 'access_token', path: '/' }],
    [{ name: 'csrf_token', path: '/' }],
    [{ name: 'refresh_token', path: '/backend-api/auth' }],
  ])
})
