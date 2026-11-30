import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { signOut } from '@/client/generated'
import { router } from '@/test-utils/nextNavigation'

import { AccountNavItem } from './AccountNavItem'

const { push: mockPush } = router

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

vi.mock('@/client/generated', () => ({
  signOut: vi.fn(),
}))

function clearCookies() {
  document.cookie = 'csrf_token=; expires=Thu, 01 Jan 1970 00:00:00 GMT; path=/'
}

afterEach(() => {
  clearCookies()
  vi.restoreAllMocks()
})

describe('AccountNavItem', () => {
  it('renders a sign in link when there is no session cookie', async () => {
    render(<AccountNavItem className="link" />)

    const link = await screen.findByRole('link', { name: 'Sign in' })
    expect(link).toHaveAttribute('href', '/auth/sign-in')
    expect(link).toHaveClass('link')
  })

  it('signs out and redirects home when there is a session cookie', async () => {
    document.cookie = 'csrf_token=abc; path=/'
    vi.mocked(signOut).mockImplementation(() => {
      clearCookies()
      return Promise.resolve({ data: undefined, error: undefined }) as ReturnType<typeof signOut>
    })

    render(<AccountNavItem />)
    await userEvent.setup().click(await screen.findByRole('button', { name: 'Sign out' }))

    await waitFor(() => expect(mockPush).toHaveBeenCalledWith('/'))
    expect(await screen.findByRole('link', { name: 'Sign in' })).toBeInTheDocument()
  })
})
