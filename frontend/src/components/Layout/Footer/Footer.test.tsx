import { render, screen, within } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'

import { Footer } from './Footer'
import { partnerLogos } from './partnerLogos'

vi.mock('next/image', async () => ({
  default: (await import('@/test-utils/nextMocks')).NextImageMock,
}))

vi.mock('./Legal/Legal', () => ({
  Legal: () => <div data-testid="legal" />,
}))

describe('Footer', () => {
  it('renders a contentinfo landmark', () => {
    const { asFragment } = render(<Footer />)

    expect(screen.getByRole('contentinfo')).toBeInTheDocument()
    expect(asFragment()).toMatchSnapshot()
  })

  it('has the footer data-component attribute', () => {
    render(<Footer />)

    expect(screen.getByRole('contentinfo').getAttribute('data-component')).toBe('footer')
  })

  it('renders NICE as the provider', () => {
    render(<Footer />)

    const provider = screen.getByRole('region', { name: 'Provided by' })
    expect(
      within(provider).getByRole('img', {
        name: 'National Institute for Health and Care Excellence',
      }),
    ).toBeInTheDocument()
  })

  it('renders every partner logo in order', () => {
    render(<Footer />)

    const partners = screen.getByRole('region', { name: 'In association with' })
    const images = within(within(partners).getByRole('list')).getAllByRole('img')
    expect(images.map((image) => image.getAttribute('alt'))).toEqual([
      'Association of the British Pharmaceutical Industry',
      'Department of Health and Social Care',
      'Department of Health Northern Ireland',
      'Medicines UK',
      'Scottish Government',
      'Welsh Government',
    ])
    expect(images).toHaveLength(partnerLogos.length)
  })

  it('hides the logos but keeps the legal links when showLogos is false', () => {
    render(<Footer showLogos={false} />)

    expect(screen.queryByRole('region', { name: 'Provided by' })).not.toBeInTheDocument()
    expect(screen.queryByRole('region', { name: 'In association with' })).not.toBeInTheDocument()
    expect(screen.queryByRole('img')).not.toBeInTheDocument()
    expect(screen.getByTestId('legal')).toBeInTheDocument()
  })

  it('renders Legal as a child', () => {
    render(<Footer />)

    expect(screen.getByTestId('legal')).toBeInTheDocument()
  })
})
