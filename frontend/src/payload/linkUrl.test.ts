import { describe, expect, it } from 'vitest'

import { isAllowedLinkUrl } from './linkUrl'

describe('isAllowedLinkUrl', () => {
  it.each([
    '/',
    '/about-us/history?tab=1#top',
    'https://www.nice.org.uk',
    'http://example.com/page',
    'mailto:support@example.test',
    'tel:+441234567890',
  ])('allows %s', (url) => {
    expect(isAllowedLinkUrl(url)).toBe(true)
  })

  it.each([
    '',
    'about-us',
    'www.nice.org.uk',
    '//example.com',
    '/\\example.com',
    '/\t/example.com',
    'javascript:alert(1)',
    'java\nscript:alert(1)',
    'data:text/html,test',
  ])('rejects %j', (url) => {
    expect(isAllowedLinkUrl(url)).toBe(false)
  })
})
