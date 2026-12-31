const allowedProtocols = new Set(['https:', 'mailto:', 'tel:'])

/**
 * Whether an editor-supplied link is safe to render: a path on this site, or an absolute URL
 * with an allowed protocol. Rejects http and script URLs, protocol-relative URLs and relative paths.
 */
export function isAllowedLinkUrl(value: string): boolean {
  // Browsers ignore control characters and treat backslashes as slashes when parsing URLs.
  if (/[\s\\\p{Cc}]/u.test(value)) return false
  if (value.startsWith('/')) return !value.startsWith('//')

  // Not URL.parse: this also runs in the browser, and Safari before 18 lacks it.
  return URL.canParse(value) && allowedProtocols.has(new URL(value).protocol)
}
