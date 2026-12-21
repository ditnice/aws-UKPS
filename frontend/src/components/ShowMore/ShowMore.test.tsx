import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { ShowMore } from './ShowMore'
import styles from './ShowMore.module.scss'

let user: ReturnType<typeof userEvent.setup>
const resizeCallbacks: ResizeObserverCallback[] = []

// jsdom does no layout, so the heights the component compares are set by hand.
const setHeights = (scrollHeight: number, clientHeight: number) => {
  vi.spyOn(HTMLElement.prototype, 'scrollHeight', 'get').mockReturnValue(scrollHeight)
  vi.spyOn(HTMLElement.prototype, 'clientHeight', 'get').mockReturnValue(clientHeight)
}

beforeEach(() => {
  user = userEvent.setup()
  resizeCallbacks.length = 0
  vi.stubGlobal(
    'ResizeObserver',
    class {
      constructor(callback: ResizeObserverCallback) {
        resizeCallbacks.push(callback)
      }
      observe() {}
      disconnect() {}
    },
  )
})

afterEach(() => {
  vi.restoreAllMocks()
  vi.unstubAllGlobals()
})

describe('ShowMore', () => {
  it('shows the full text and no button when the text fits', () => {
    setHeights(40, 40)

    render(<ShowMore>Short text</ShowMore>)

    expect(screen.getByText('Short text')).toBeInTheDocument()
    expect(screen.queryByRole('button')).toBeNull()
  })

  it('clamps the text and offers "Show more" when the text overflows', () => {
    setHeights(120, 40)

    render(<ShowMore>Long text</ShowMore>)

    const button = screen.getByRole('button', { name: 'Show more' })
    expect(button).toHaveAttribute('aria-expanded', 'false')
    expect(screen.getByText('Long text')).toHaveClass(styles.clamped)
    expect(button).toHaveAttribute('aria-controls', screen.getByText('Long text').id)
  })

  it('adds the visually hidden text to the button name', async () => {
    setHeights(120, 40)
    render(<ShowMore visuallyHiddenText="indication for record 123">Long text</ShowMore>)

    await user.click(screen.getByRole('button', { name: 'Show more indication for record 123' }))

    expect(
      screen.getByRole('button', { name: 'Show less indication for record 123' }),
    ).toBeInTheDocument()
  })

  it('passes the number of lines to the clamp', () => {
    setHeights(120, 40)

    render(<ShowMore lines={2}>Long text</ShowMore>)

    expect(screen.getByText('Long text').style.getPropertyValue('--show-more-lines')).toBe('2')
  })

  it('expands and collapses, keeping the button while expanded', async () => {
    setHeights(120, 40)
    render(<ShowMore>Long text</ShowMore>)

    await user.click(screen.getByRole('button', { name: 'Show more' }))

    // Unclamped text fits, so a re-measure would hide the button if it were not kept.
    setHeights(120, 120)
    const expanded = screen.getByRole('button', { name: 'Show less' })
    expect(expanded).toHaveAttribute('aria-expanded', 'true')
    expect(screen.getByText('Long text')).not.toHaveClass(styles.clamped)

    // Clamp is back on
    setHeights(120, 40)
    await user.click(expanded)

    expect(screen.getByRole('button', { name: 'Show more' })).toHaveAttribute(
      'aria-expanded',
      'false',
    )
    expect(screen.getByText('Long text')).toHaveClass(styles.clamped)
  })
})
