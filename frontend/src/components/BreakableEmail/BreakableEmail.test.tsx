import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'

import { BreakableEmail } from './BreakableEmail'

const breakPoints = (container: HTMLElement) =>
  [...(container.querySelector('span')?.childNodes ?? [])]
    .map((node) => (node.nodeName === 'WBR' ? '|' : node.textContent))
    .join('')

describe('BreakableEmail', () => {
  it('shows the whole address', () => {
    render(<BreakableEmail email="jo.bloggs@acme-pharma.example.com" />)

    expect(screen.getByText('jo.bloggs@acme-pharma.example.com')).toBeInTheDocument()
  })

  it('can break after the @ and before each dot in the domain', () => {
    const { container } = render(<BreakableEmail email="jo.bloggs@acme-pharma.example.com" />)

    expect(breakPoints(container)).toBe('jo.bloggs@|acme-pharma|.example|.com')
  })

  it('shows text without an @ unchanged', () => {
    render(<BreakableEmail email="not-an-email" />)

    expect(screen.getByText('not-an-email')).toBeInTheDocument()
  })
})
