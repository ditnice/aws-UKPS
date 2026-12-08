import { describe, expect, it } from 'vitest'

import { parseQaDecidedAction } from './qaDecidedAction'

describe('parseQaDecidedAction', () => {
  it.each(['approved', 'approved-with-changes', 'rejected'])('accepts %s', (action) => {
    expect(parseQaDecidedAction(action)).toBe(action)
  })

  it.each([
    ['nothing', undefined],
    ['an empty value', ''],
    ['an action from another page', 'discarded'],
    ['the wrong case', 'Approved'],
    ['a list of values', ['approved']],
  ])('ignores %s', (_, value) => {
    expect(parseQaDecidedAction(value)).toBeUndefined()
  })
})
