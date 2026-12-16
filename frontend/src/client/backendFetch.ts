import { cache } from 'react'
import 'server-only'

import { getServerEnv } from '@/env/server'

// Next stops sharing identical GETs within a render once a fetch has a signal, so share them here.
// Outside a render, such as in a server action, `cache` returns a new map each time.
const getRenderRequests = cache(() => new Map<string, Promise<Response>>())

/** Fetches from the backend, giving up after BACKEND_API_TIMEOUT_MS. */
export const backendFetch: typeof fetch = async (input, init) => {
  const isShareable =
    !(input instanceof Request) && (init?.method ?? 'GET') === 'GET' && !init?.signal

  if (!isShareable) {
    return fetchWithTimeout(input, init)
  }

  const requests = getRenderRequests()
  const key = JSON.stringify([input.toString(), [...new Headers(init?.headers)]])
  const request = requests.get(key) ?? fetchWithTimeout(input, init)
  requests.set(key, request)

  return (await request).clone()
}

const fetchWithTimeout: typeof fetch = (input, init) => {
  const timeoutSignal = AbortSignal.timeout(getServerEnv().BACKEND_API_TIMEOUT_MS)
  const callerSignal = init?.signal ?? (input instanceof Request ? input.signal : undefined)

  return globalThis.fetch(input, {
    ...init,
    signal: callerSignal ? AbortSignal.any([callerSignal, timeoutSignal]) : timeoutSignal,
  })
}
