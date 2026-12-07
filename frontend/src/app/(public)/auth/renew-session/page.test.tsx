import { render, screen } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'

import RenewSessionPage from './page'

vi.mock('./_components/RenewSession', () => ({
  RenewSession: ({ returnTo, attempted }: { returnTo: string; attempted: boolean }) => (
    <p data-testid="renew-session">{`${returnTo} ${attempted}`}</p>
  ),
}))

async function renderPage(searchParams: { returnTo?: string; attempted?: string }) {
  render(await RenewSessionPage({ searchParams: Promise.resolve(searchParams) }))
  return screen.getByTestId('renew-session').textContent
}

describe('RenewSessionPage', () => {
  it('passes a safe portal returnTo and whether renewal was attempted', async () => {
    expect(await renderPage({ returnTo: '/portal/records?page=2', attempted: '1' })).toBe(
      '/portal/records?page=2 true',
    )
  })

  it.each(['https://example.com/portal', '/\\example.com', '/auth/sign-in', undefined])(
    'replaces the unsafe returnTo %s with /portal',
    async (returnTo) => {
      expect(await renderPage({ returnTo })).toBe('/portal false')
    },
  )
})
