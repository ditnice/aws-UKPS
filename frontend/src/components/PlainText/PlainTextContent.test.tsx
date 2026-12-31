import { render, screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'

import PlainTextContent from './PlainTextContent'

describe('PlainTextContent', () => {
  it.each(['', '   ', '\n\n \n'])('renders no content for blank input: %j', (text) => {
    const { container } = render(<PlainTextContent text={text} />)
    expect(container).toBeEmptyDOMElement()
  })

  it('separates paragraphs at blank lines and trims surrounding whitespace', () => {
    const { container } = render(
      <PlainTextContent text={'  First paragraph  \n \n Second paragraph  '} />,
    )
    const paragraphs = container.querySelectorAll('p')

    expect(paragraphs).toHaveLength(2)
    expect(paragraphs[0]).toHaveTextContent('First paragraph')
    expect(paragraphs[1]).toHaveTextContent('Second paragraph')
  })

  it('preserves single line breaks within a paragraph', () => {
    const { container } = render(<PlainTextContent text={'First line\nSecond line\nThird line'} />)

    expect(container.querySelectorAll('p')).toHaveLength(1)
    expect(container.querySelectorAll('br')).toHaveLength(2)
    expect(screen.getByText('First line')).toBeInTheDocument()
    expect(screen.getByText('Second line')).toBeInTheDocument()
    expect(screen.getByText('Third line')).toBeInTheDocument()
  })

  it('renders bullet-only blocks as lists alongside ordinary paragraphs', () => {
    const { container } = render(
      <PlainTextContent text={'Introduction\n\n - First item\n - Second item\n\nConclusion'} />,
    )
    const list = screen.getByRole('list')

    expect(
      within(list)
        .getAllByRole('listitem')
        .map((item) => item.textContent),
    ).toEqual(['First item', 'Second item'])
    expect(container.querySelectorAll('p')).toHaveLength(2)
    expect(screen.getByText('Introduction')).toBeInTheDocument()
    expect(screen.getByText('Conclusion')).toBeInTheDocument()
  })

  it('keeps mixed bullet and ordinary lines as a paragraph', () => {
    const { container } = render(<PlainTextContent text={'- Bullet\nOrdinary line'} />)

    expect(screen.queryByRole('list')).not.toBeInTheDocument()
    expect(container.querySelectorAll('p')).toHaveLength(1)
    expect(container.querySelectorAll('br')).toHaveLength(1)
  })

  it('renders HTML-looking input as text rather than executable markup', () => {
    const text = '<script>alert("unsafe")</script> <img src=x onerror=alert(1)>'
    const { container } = render(<PlainTextContent text={text} />)

    expect(screen.getByText(text)).toBeInTheDocument()
    expect(container.querySelector('script, img')).toBeNull()
  })

  describe('links', () => {
    it.each(['https://www.england.nhs.uk/', 'https://example.com/wiki/Aspirin_(drug)'])(
      'opens %s in a new tab',
      (url) => {
        const { container } = render(
          <PlainTextContent allowLinks text={`Before [label](${url}), after`} />,
        )

        const link = screen.getByRole('link', { name: 'label (opens in a new tab)' })
        expect(link).toHaveAttribute('href', url)
        expect(link).toHaveAttribute('target', '_blank')
        expect(link).toHaveAttribute('rel', 'noopener noreferrer')
        expect(container).toHaveTextContent('Before label (opens in a new tab), after')
      },
    )

    it.each(['mailto:test@example.com', '/example'])('opens %s in the same tab', (url) => {
      const { container } = render(
        <PlainTextContent allowLinks text={`Before [label](${url}), after`} />,
      )

      const link = screen.getByRole('link', { name: 'label' })
      expect(link).toHaveAttribute('href', url)
      expect(link).not.toHaveAttribute('target')
      expect(container).toHaveTextContent('Before label, after')
    })

    it('renders several links in paragraphs and lists', () => {
      render(
        <PlainTextContent
          allowLinks
          text={'[One](/one) and [Two](/two)\n\n- [Three](/three)\n- Four'}
        />,
      )

      expect(screen.getAllByRole('link').map((link) => link.textContent)).toEqual([
        'One',
        'Two',
        'Three',
      ])
    })

    it.each([
      '[label](javascript:alert)',
      '[label](http://example.com)',
      '[label](//example.com)',
      '[label](example)',
      '[label]()',
      '[ ](/example)',
      '[label] (/example)',
    ])('leaves %s as text', (text) => {
      const { container } = render(<PlainTextContent allowLinks text={text} />)

      expect(screen.queryByRole('link')).not.toBeInTheDocument()
      expect(container.textContent).toBe(text)
    })

    it('keeps a safe link that follows an unsafe one', () => {
      const { container } = render(
        <PlainTextContent allowLinks text="[Bad](javascript:x) then [Good](/good)" />,
      )

      expect(screen.getAllByRole('link')).toHaveLength(1)
      expect(container).toHaveTextContent('[Bad](javascript:x) then Good')
    })

    it('does not render links by default', () => {
      render(<PlainTextContent text="[label](/example)" />)

      expect(screen.queryByRole('link')).not.toBeInTheDocument()
      expect(screen.getByText('[label](/example)')).toBeInTheDocument()
    })
  })
})
