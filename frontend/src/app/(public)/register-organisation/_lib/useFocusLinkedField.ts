'use client'

import { useEffect } from 'react'

/**
 * Moves to the field named in the URL's fragment, such as `#signingAuthorityRole` from a check your
 * answers Change link. The browser can't do this itself, as the fields are only drawn once the
 * saved answers have been read. Call it from the component that draws the fields.
 */
export function useFocusLinkedField() {
  useEffect(() => {
    const id = decodeURIComponent(window.location.hash.slice(1))
    const field = id ? document.getElementById(id) : null
    if (!(field instanceof HTMLInputElement)) return
    // The label above the field stays in view, as when following an error summary link.
    const target = field.labels?.[0] ?? field
    target.scrollIntoView?.({ block: 'start' })
    field.focus({ preventScroll: true })
  }, [])
}
