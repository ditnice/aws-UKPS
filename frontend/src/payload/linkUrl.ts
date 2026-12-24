const allowedProtocols = new Set(['http:', 'https:', 'mailto:', 'tel:'])

/**
 * Whether an editor-supplied link is safe to render: a path on this site, or an absolute URL
 * with an allowed protocol. Rejects script URLs, protocol-relative URLs and relative paths.
 */
export function isAllowedLinkUrl(value: string): boolean {
  // Browsers ignore control characters and treat backslashes as slashes when parsing URLs.
  if (/[\s\\\p{Cc}]/u.test(value)) return false
  if (value.startsWith('/')) return !value.startsWith('//')

  const url = URL.parse(value)
  return url !== null && allowedProtocols.has(url.protocol)
}
