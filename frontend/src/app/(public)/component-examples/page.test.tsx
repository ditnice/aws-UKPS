import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'

import ComponentExamplesPage, { metadata } from './page'

describe('ComponentExamplesPage', () => {
  it('shows the example blocks', () => {
    render(<ComponentExamplesPage />)

    expect(screen.getByRole('heading', { level: 1, name: /Component examples$/ })).toBeVisible()
    expect(screen.getByRole('heading', { name: 'Panel: impact' })).toBeVisible()
    expect(screen.getByRole('table', { name: 'Example table' })).toBeVisible()
  })

  it('is kept out of search results', () => {
    expect(metadata.robots).toEqual({ index: false, follow: false })
  })
})
