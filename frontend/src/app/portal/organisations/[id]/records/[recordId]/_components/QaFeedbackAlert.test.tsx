import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'

import { QaFeedbackAlert } from './QaFeedbackAlert'

describe('QaFeedbackAlert', () => {
  it.each([
    ['required', 'Changes to record required', 'the following revisions are required:'],
    ['requested', 'Changes to record requested', 'have been requested but are not mandatory:'],
  ] as const)('explains the %s changes', (variant, heading, intro) => {
    render(<QaFeedbackAlert variant={variant} note="Fix the indication." />)

    expect(screen.getByRole('heading', { level: 3, name: heading })).toBeInTheDocument()
    expect(screen.getByText(new RegExp(intro))).toBeInTheDocument()
    expect(screen.getByText('Fix the indication.')).toBeInTheDocument()
  })

  it('shows each paragraph of the note separately', () => {
    render(<QaFeedbackAlert variant="required" note={'First change.\n\nSecond change.'} />)

    const first = screen.getByText('First change.').closest('p')
    const second = screen.getByText('Second change.').closest('p')

    expect(first).not.toBeNull()
    expect(second).not.toBeNull()
    expect(first).not.toBe(second)
  })

  it('shows markup in the note as text', () => {
    const { container } = render(
      <QaFeedbackAlert variant="required" note="<b>Fix</b> the indication." />,
    )

    expect(screen.getByText('<b>Fix</b> the indication.')).toBeInTheDocument()
    expect(container.querySelector('b')).toBeNull()
  })
})
