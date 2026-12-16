import { beforeEach, describe, expect, it, vi } from 'vitest'

import { backendFetch } from './backendFetch'

const render = vi.hoisted(() => ({ id: 0 }))

vi.mock('server-only', () => ({}))
vi.mock('@/env/server', () => ({ getServerEnv: () => ({ BACKEND_API_TIMEOUT_MS: 2500 }) }))
// React only memoises `cache` in the react-server build.
vi.mock('react', async (importOriginal) => ({
  ...(await importOriginal<typeof import('react')>()),
  cache: <T>(create: () => T) => {
    const values = new Map<number, T>()
    return () => {
      const value = values.get(render.id) ?? create()
      values.set(render.id, value)
      return value
    }
  },
}))

type FetchArgs = [input: string, init?: RequestInit]

const url = 'https://api.example.test/users/me'
const fetchMock = vi.fn<typeof fetch>()

const stall: typeof fetch = (_input, init) =>
  new Promise((_resolve, reject) => {
    init?.signal?.addEventListener('abort', () => reject(init.signal?.reason))
  })

beforeEach(() => {
  render.id += 1
  fetchMock.mockReset()
  fetchMock.mockImplementation(async () => Response.json({ id: 1 }))
  vi.stubGlobal('fetch', fetchMock)
})

describe('backendFetch', () => {
  it.each(['GET', 'POST'])('aborts a stalled %s after the configured timeout', async (method) => {
    const timeout = new AbortController()
    const timeoutSpy = vi.spyOn(AbortSignal, 'timeout').mockReturnValueOnce(timeout.signal)
    fetchMock.mockImplementation(stall)

    const response = backendFetch(url, { method })
    timeout.abort(new DOMException('Timed out', 'TimeoutError'))

    await expect(response).rejects.toMatchObject({ name: 'TimeoutError' })
    expect(timeoutSpy).toHaveBeenCalledWith(2500)
  })

  it('gives each request its own timeout', async () => {
    await backendFetch(url, { method: 'POST' })
    await backendFetch(url, { method: 'POST' })

    const [first, second] = fetchMock.mock.calls.map(([, init]) => init?.signal)
    expect(first).toBeInstanceOf(AbortSignal)
    expect(second).not.toBe(first)
  })

  it('still aborts when the caller aborts', async () => {
    const caller = new AbortController()
    fetchMock.mockImplementation(stall)

    const response = backendFetch(url, { signal: caller.signal })
    caller.abort(new Error('Cancelled'))

    await expect(response).rejects.toThrow('Cancelled')
  })

  it('shares identical GETs within a render', async () => {
    const init = { headers: { Cookie: 'access_token=a' } }
    const responses = await Promise.all([backendFetch(url, init), backendFetch(url, init)])

    expect(fetchMock).toHaveBeenCalledOnce()
    await expect(Promise.all(responses.map((response) => response.json()))).resolves.toEqual([
      { id: 1 },
      { id: 1 },
    ])
  })

  it('does not share GETs between renders', async () => {
    await backendFetch(url)
    render.id += 1
    await backendFetch(url)

    expect(fetchMock).toHaveBeenCalledTimes(2)
  })

  it.each<{ name: string; first: FetchArgs; second: FetchArgs }>([
    { name: 'different URLs', first: [url], second: [`${url}/organisations`] },
    {
      name: 'different headers',
      first: [url, { headers: { Cookie: 'access_token=a' } }],
      second: [url, { headers: { Cookie: 'access_token=b' } }],
    },
    { name: 'mutations', first: [url, { method: 'POST' }], second: [url, { method: 'POST' }] },
  ])('does not share $name', async ({ first, second }) => {
    await backendFetch(...first)
    await backendFetch(...second)

    expect(fetchMock).toHaveBeenCalledTimes(2)
  })
})
