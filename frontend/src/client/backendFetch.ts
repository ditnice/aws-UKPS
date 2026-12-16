import { cache } from 'react'
import 'server-only'

import { getServerEnv } from '@/env/server'

// Next stops sharing identical GETs within a render once a fetch has a signal, so share them here.
// Outside a render, such as in a server action, `cache` returns a new map each time.
const getRenderRequests = cache(() => new Map<string, Promise<Response>>())

/**
 * Gives up on GETs after BACKEND_API_TIMEOUT_MS, unless the caller passes a signal. Mutations have
 * no timeout because aborting one can cancel the backend partway through its work.
 */
export const backendFetch: typeof fetch = async (input, init) => {
  if (input instanceof Request || (init?.method ?? 'GET') !== 'GET' || init?.signal) {
    return globalThis.fetch(input, init)
  }

  const requests = getRenderRequests()
  const key = JSON.stringify([input.toString(), [...new Headers(init?.headers)]])
  const request =
    requests.get(key) ??
    globalThis.fetch(input, {
      ...init,
      signal: AbortSignal.timeout(getServerEnv().BACKEND_API_TIMEOUT_MS),
    })
  requests.set(key, request)

  return (await request).clone()
}
