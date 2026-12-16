import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'

import { PageWidth } from './PageWidth'

describe('PageWidth', () => {
  it('marks its content with the width for the layout to apply', () => {
    render(
      <PageWidth width="three-quarters">
        <p>Wide table</p>
      </PageWidth>,
    )

    expect(screen.getByText('Wide table').parentElement).toHaveAttribute(
      'data-page-width',
      'three-quarters',
    )
  })
})
