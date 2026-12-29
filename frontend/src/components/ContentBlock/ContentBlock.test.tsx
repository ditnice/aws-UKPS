import { render, screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'

import type { ContentBlock as ContentBlockData } from '@/payload/DefaultPages'

import { ContentBlock } from './ContentBlock'

const text = { heading: 'Heading', body: 'First paragraph\n\nSecond paragraph' }
const renderBlock = (block: ContentBlockData) => render(<ContentBlock block={block} id="b1" />)

describe('ContentBlock', () => {
  it('renders cards, linking only those with a URL', () => {
    renderBlock({
      blockType: 'cards',
      items: [
        { heading: 'Linked', summary: 'One', url: '/linked', tag: 'New' },
        { heading: 'Unlinked', summary: 'Two' },
      ],
    })

    const [linked, unlinked] = screen.getAllByRole('listitem')
    expect(within(linked).getByRole('link', { name: 'Linked' })).toHaveAttribute('href', '/linked')
    expect(within(linked).getByText('New')).toBeInTheDocument()
    expect(within(unlinked).getByRole('heading', { level: 2, name: 'Unlinked' })).toBeVisible()
    expect(within(unlinked).queryByRole('link')).toBeNull()
  })

  it.each([
    ['default', 'panel'],
    ['impact', 'panel--impact'],
  ] as const)('renders the %s panel', (variant, component) => {
    const { container } = renderBlock({ blockType: 'panel', ...text, variant })

    expect(container.querySelector(`[data-component="${component}"]`)).toBeInTheDocument()
    expect(screen.getByRole('heading', { level: 2, name: 'Heading' })).toBeInTheDocument()
    expect(screen.getByText('Second paragraph')).toBeInTheDocument()
  })

  it.each([
    ['default', 'btn--cta'],
    ['subtle', 'btn'],
  ] as const)('renders the %s action banner with a link button', (variant, buttonClass) => {
    renderBlock({
      blockType: 'actionBanner',
      ...text,
      buttonLabel: 'Register',
      buttonUrl: '/register-organisation',
      variant,
    })

    const link = screen.getByRole('link', { name: 'Register' })
    expect(link).toHaveAttribute('href', '/register-organisation')
    expect(link).toHaveClass(buttonClass)
  })

  it('renders an alert without interrupting screen readers', () => {
    const { container } = renderBlock({ blockType: 'alert', ...text, type: 'error' })

    expect(container.querySelector('[data-component="alert--error"]')).toHaveAttribute(
      'aria-live',
      'polite',
    )
    expect(screen.queryByRole('alert')).toBeNull()
  })

  it('renders a captioned table', () => {
    renderBlock({
      blockType: 'table',
      caption: 'Key dates',
      columns: ['Event', 'Date'],
      rows: [
        ['Launch', '1 May'],
        ['Review', ''],
      ],
    })

    const table = screen.getByRole('table', { name: 'Key dates' })
    expect(within(table).getAllByRole('columnheader')).toHaveLength(2)
    expect(within(table).getAllByRole('row')).toHaveLength(3)
    expect(within(table).getByRole('cell', { name: '1 May' })).toBeInTheDocument()
  })

  it('renders a button as a link', () => {
    renderBlock({
      blockType: 'button',
      label: 'Visit NICE',
      url: 'https://www.nice.org.uk',
      variant: 'secondary',
    })

    const link = screen.getByRole('link', { name: 'Visit NICE' })
    expect(link).toHaveAttribute('href', 'https://www.nice.org.uk')
    expect(link).toHaveClass('btn--secondary')
  })

  it('renders a tag', () => {
    renderBlock({ blockType: 'tag', text: 'Updated', colour: 'green' })

    expect(screen.getByText('Updated')).toHaveAttribute('data-component', 'tag')
  })

  it.each([true, false])('renders a badge with large set to %s', (large) => {
    renderBlock({ blockType: 'badge', text: 'Urgent', colour: 'red', large })

    const badge = screen.getByText('Urgent')
    expect(badge).toHaveAttribute('data-component', 'badge')
    expect(badge.className.includes('large')).toBe(large)
  })

  it('renders a full bleed section labelled by its heading', () => {
    const { container } = renderBlock({
      blockType: 'fullBleed',
      ...text,
      variant: 'dark',
      padding: 'large',
    })

    expect(screen.getByRole('region', { name: 'Heading' })).toBeInTheDocument()
    expect(container.querySelector('.full-bleed--dark')).toHaveClass('full-bleed--padding-large')
  })
})
