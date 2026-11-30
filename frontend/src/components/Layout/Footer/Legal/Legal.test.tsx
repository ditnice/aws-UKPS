import { render, screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'

import { Legal } from './Legal'

const legalLinks = [
  { name: 'Terms and conditions', href: 'https://www.nice.org.uk/terms-and-conditions' },
  { name: 'Accessibility', href: 'https://www.nice.org.uk/accessibility' },
  { name: 'Contact us', href: 'https://www.nice.org.uk/get-involved/contact-us' },
  { name: 'Cookies', href: 'https://www.nice.org.uk/cookies' },
]

describe('Legal', () => {
  it('renders the legal menu navigation landmark', () => {
    render(<Legal />)

    expect(screen.getByRole('navigation', { name: 'Legal menu' })).toBeInTheDocument()
  })

  it.each(legalLinks)('renders the $name link', ({ name, href }) => {
    render(<Legal />)

    expect(screen.getByRole('link', { name }).getAttribute('href')).toBe(href)
  })

  it('renders only the design links, in order', () => {
    render(<Legal />)

    const links = within(screen.getByRole('navigation', { name: 'Legal menu' })).getAllByRole(
      'link',
    )
    expect(links.map((link) => link.textContent)).toEqual(legalLinks.map(({ name }) => name))
  })

  it('does not render a copyright notice', () => {
    render(<Legal />)

    expect(screen.queryByText(/All rights reserved/)).not.toBeInTheDocument()
  })
})
