import { describe, expect, it } from 'vitest'

import { isStepUpTokenRetained } from './isStepUpTokenRetained'

const type = 'urn:ukps:problem:step-up-token-retained'

describe('isStepUpTokenRetained', () => {
  it('recognises a retained step-up token', () => {
    expect(isStepUpTokenRetained({ status: 422, type })).toBe(true)
  })

  it.each([
    ['another 422', { status: 422, type: 'about:blank' }],
    ['another status', { status: 400, type }],
    ['no problem', undefined],
  ])('ignores %s', (_, problem) => {
    expect(isStepUpTokenRetained(problem)).toBe(false)
  })
})
