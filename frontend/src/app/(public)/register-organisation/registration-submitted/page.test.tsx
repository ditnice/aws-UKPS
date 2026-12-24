import { render, screen } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'

import { navigationState } from '@/test-utils/nextNavigation'

import RegistrationSubmitted from './page'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

const renderWith = async (search: Record<string, string>) => {
  navigationState.searchParams = new URLSearchParams(search)
  render(await RegistrationSubmitted({ searchParams: Promise.resolve(search) }))
}

const bannerName = 'Registration request submitted'

describe('RegistrationSubmitted', () => {
  it('shows the submitted banner above what happens next on arrival', async () => {
    await renderWith({ action: 'submitted' })

    const banner = screen.getByRole('heading', { level: 3, name: bannerName })
    const heading = screen.getByRole('heading', { level: 1, name: 'What happens next' })

    expect(banner.compareDocumentPosition(heading)).toBe(Node.DOCUMENT_POSITION_FOLLOWING)
  })

  it('removes the action from the address bar so a reload does not show the banner again', async () => {
    window.history.replaceState(
      null,
      '',
      '/register-organisation/registration-submitted?action=submitted',
    )

    await renderWith({ action: 'submitted' })

    expect(window.location.search).toBe('')
  })

  it.each<Record<string, string>>([{}, { action: 'other' }])(
    'shows what happens next without the banner for %j',
    async (search) => {
      await renderWith(search)

      expect(
        screen.getByRole('heading', { level: 1, name: 'What happens next' }),
      ).toBeInTheDocument()
      expect(screen.queryByRole('heading', { name: bannerName })).not.toBeInTheDocument()
    },
  )
})
