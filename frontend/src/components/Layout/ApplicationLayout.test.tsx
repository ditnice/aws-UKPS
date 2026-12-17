import { render, screen, within } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'

import { ApplicationLayout } from './ApplicationLayout'

type MockComponentProps = { children: import('react').ReactNode }

vi.mock('next/link', async () => ({
  default: (await import('@/test-utils/nextMocks')).NextLinkMock,
}))

vi.mock('next/image', async () => ({
  default: (await import('@/test-utils/nextMocks')).NextImageMock,
}))

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

vi.mock('@nice-digital/nds-container', () => ({
  Container: ({ children }: MockComponentProps) => <div data-testid="container">{children}</div>,
}))

describe('ApplicationLayout', () => {
  it('renders the application chrome around children', () => {
    const links = [{ href: '/test', label: 'Test link' }]
    render(<ApplicationLayout links={links}>Page content</ApplicationLayout>)

    const main = screen.getByRole('main')
    expect(within(main).getByText('Page content')).toBeInTheDocument()
    expect(screen.getByRole('banner', { name: 'Site header' })).toBeInTheDocument()
    expect(screen.getByRole('contentinfo')).toBeInTheDocument()
    expect(main).toHaveAttribute('id', 'content-start')
    expect(screen.getByRole('link', { name: 'Skip to content' })).toHaveAttribute(
      'href',
      '#content-start',
    )
  })

  it('shows the footer logos by default', () => {
    render(<ApplicationLayout links={[]}>Page content</ApplicationLayout>)

    expect(
      within(screen.getByRole('contentinfo')).getByRole('region', { name: 'Provided by' }),
    ).toBeInTheDocument()
  })

  it('marks the layout with the default page width for the styles to apply', () => {
    render(
      <ApplicationLayout links={[]} pageWidth="three-quarters">
        Page content
      </ApplicationLayout>,
    )

    expect(screen.getByRole('main').parentElement).toHaveAttribute(
      'data-page-width',
      'three-quarters',
    )
  })

  it('has no default page width unless one is given', () => {
    render(<ApplicationLayout links={[]}>Page content</ApplicationLayout>)

    expect(screen.getByRole('main').parentElement).not.toHaveAttribute('data-page-width')
  })

  it('hides the footer logos when showFooterLogos is false', () => {
    render(
      <ApplicationLayout links={[]} showFooterLogos={false}>
        Page content
      </ApplicationLayout>,
    )

    const footer = screen.getByRole('contentinfo')
    expect(within(footer).queryByRole('img')).not.toBeInTheDocument()
    expect(within(footer).getByRole('navigation', { name: 'Legal menu' })).toBeInTheDocument()
  })
})
