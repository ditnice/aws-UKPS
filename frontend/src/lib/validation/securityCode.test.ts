import { describe, expect, it } from 'vitest'

import { errorMessages } from '@/lib/form/errorMessages'

import { securityCodeSchema } from './securityCode'

describe('securityCodeSchema', () => {
  it.each(['123456', ' 123 456 ', '123-456'])('normalises %j', (value) => {
    expect(securityCodeSchema.parse(value)).toBe('123456')
  })

  it.each([
    ['', errorMessages.securityCodeRequired],
    ['  ', errorMessages.securityCodeRequired],
    ['12345', errorMessages.securityCodeFormat],
    ['12345a', errorMessages.securityCodeFormat],
  ])('rejects %j', (value, message) => {
    const result = securityCodeSchema.safeParse(value)

    expect(result.error?.issues.map((issue) => issue.message)).toEqual([message])
  })
})
