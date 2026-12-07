// @vitest-environment jsdom

import { afterEach, describe, expect, it, vi } from 'vitest'

import { clearQaDecision, loadQaDecision, saveQaDecision } from './qaDecisionStorage'

afterEach(() => {
  sessionStorage.clear()
  vi.restoreAllMocks()
})

describe('qaDecisionStorage', () => {
  it('loads the decision saved for the record', () => {
    expect(saveQaDecision(42, { decision: 'Reject', details: 'Missing indication' })).toBe(true)

    expect(loadQaDecision(42)).toEqual({ decision: 'Reject', details: 'Missing indication' })
  })

  it('loads a decision that has no details', () => {
    saveQaDecision(42, { decision: 'Approve' })

    expect(loadQaDecision(42)).toEqual({ decision: 'Approve' })
  })

  it('keeps decisions apart by record', () => {
    saveQaDecision(42, { decision: 'Approve' })

    expect(loadQaDecision(43)).toBeUndefined()
  })

  it('forgets a cleared decision', () => {
    saveQaDecision(42, { decision: 'Approve' })

    clearQaDecision(42)

    expect(loadQaDecision(42)).toBeUndefined()
  })

  it('does not forget the decisions of other records when one is cleared', () => {
    saveQaDecision(42, { decision: 'Approve' })
    saveQaDecision(43, { decision: 'Reject', details: 'Missing indication' })

    clearQaDecision(42)

    expect(loadQaDecision(43)).toEqual({ decision: 'Reject', details: 'Missing indication' })
  })

  it.each([
    ['not JSON', '{'],
    ['not an object', '"Reject"'],
    ['missing a decision', '{"details":"Why"}'],
    ['an unknown decision', '{"decision":"Banana"}'],
    ['details that are not text', '{"decision":"Reject","details":5}'],
  ])('ignores a saved decision that is %s', (_, value) => {
    sessionStorage.setItem('qa-review-decision:42', value)

    expect(loadQaDecision(42)).toBeUndefined()
  })

  it('reports when the browser blocks storage', () => {
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('blocked')
    })
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new Error('blocked')
    })
    vi.spyOn(Storage.prototype, 'removeItem').mockImplementation(() => {
      throw new Error('blocked')
    })

    expect(saveQaDecision(42, { decision: 'Reject', details: 'Why' })).toBe(false)
    expect(loadQaDecision(42)).toBeUndefined()
    expect(() => clearQaDecision(42)).not.toThrow()
  })
})
