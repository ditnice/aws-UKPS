import { describe, expect, it } from 'vitest'

import { isStepUpTokenRetained } from './isStepUpTokenRetained'

const type = 'urn:ukps:problem:step-up-token-retained'

describe('isStepUpTokenRetained', () => {
  it.each([400, 422, 429])('recognises a retained step-up token with a %i', (status) => {
    expect(isStepUpTokenRetained({ status, type })).toBe(true)
  })

  it.each([
    ['another problem type', { status: 422, type: 'about:blank' }],
    ['no problem type', { status: 422 }],
    ['no problem', undefined],
  ])('ignores %s', (_, problem) => {
    expect(isStepUpTokenRetained(problem)).toBe(false)
  })
})
