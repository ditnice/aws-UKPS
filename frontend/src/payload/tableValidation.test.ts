import { describe, expect, it } from 'vitest'

import { validateTableRows } from './tableValidation'

const columns = [{ heading: 'A' }, { heading: 'B' }]

describe('validateTableRows', () => {
  it('accepts rows with one cell per column', () => {
    expect(validateTableRows(columns, [{ cells: [{ text: '1' }, {}] }])).toBe(true)
  })

  it.each([[[{ text: '1' }]], [[{}, {}, {}]], [undefined]])(
    'reports the first row with the wrong cells: %j',
    (cells) => {
      expect(validateTableRows(columns, [{ cells: [{}, {}] }, { cells }])).toBe(
        'Row 2 must have one cell for each column (2).',
      )
    },
  )

  it('skips the check when the form passes row counts', () => {
    expect(validateTableRows(2, 1)).toBe(true)
  })
})
