import { cleanup, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { refreshUrl, resetSessionRefreshForTests } from '@/lib/auth/sessionRefresh'

import { RenewSession } from './RenewSession'

const returnTo = '/portal/records/5/indication?tab=1'
const signInHref = '/auth/sign-in?returnTo=%2Fportal%2Frecords%2F5%2Findication%3Ftab%3D1'

function stubRefresh(...responses: Array<() => Promise<Response>>) {
  const fetchMock = vi.fn<typeof fetch>()
  for (const response of responses) {
    fetchMock.mockImplementationOnce(response)
  }
  vi.stubGlobal('fetch', fetchMock)
  return fetchMock
}

const ok = () => Promise.resolve(new Response(null, { status: 200 }))
const unavailable = () => Promise.resolve(new Response(null, { status: 503 }))

let replace: ReturnType<typeof vi.fn>

beforeEach(() => {
  resetSessionRefreshForTests()
  document.cookie = 'csrf_token=test-token; path=/'
  replace = vi.fn()
  vi.stubGlobal('location', { ...globalThis.location, replace })
})

afterEach(() => {
  cleanup()
  document.cookie = 'csrf_token=; Max-Age=0; path=/'
  vi.unstubAllGlobals()
})

describe('RenewSession', () => {
  it('renews and returns to the page with the renewal marker', async () => {
    const fetchMock = stubRefresh(ok)
    render(<RenewSession returnTo={returnTo} attempted={false} />)

    expect(screen.getByRole('status')).toHaveTextContent('Renewing your session')
    await waitFor(() =>
      expect(replace).toHaveBeenCalledWith('/portal/records/5/indication?tab=1&_session_renewed=1'),
    )
    expect(fetchMock).toHaveBeenCalledWith(refreshUrl, expect.objectContaining({ method: 'POST' }))
    expect(fetchMock).toHaveBeenCalledTimes(1)
  })

  it('goes to sign-in with returnTo when the session has ended', async () => {
    stubRefresh(() =>
      Promise.resolve(Response.json({ code: 'RefreshCredentialsRejected' }, { status: 401 })),
    )
    render(<RenewSession returnTo={returnTo} attempted={false} />)

    await waitFor(() => expect(replace).toHaveBeenCalledWith(signInHref))
  })

  it('goes to sign-in without a request when there is no session', async () => {
    document.cookie = 'csrf_token=; Max-Age=0; path=/'
    const fetchMock = stubRefresh()
    render(<RenewSession returnTo={returnTo} attempted={false} />)

    await waitFor(() => expect(replace).toHaveBeenCalledWith(signInHref))
    expect(fetchMock).not.toHaveBeenCalled()
  })

  it.each([
    ['unavailable', unavailable],
    ['a network error', () => Promise.reject(new TypeError('Failed to fetch'))],
    [
      'a CSRF failure',
      () => Promise.resolve(Response.json({ code: 'CsrfValidationFailed' }, { status: 401 })),
    ],
  ])('stays with an error, Try again and sign-in after %s', async (_, response) => {
    stubRefresh(response)
    render(<RenewSession returnTo={returnTo} attempted={false} />)

    expect(await screen.findByRole('alert')).toHaveTextContent('We could not renew your session')
    expect(screen.getByRole('button', { name: 'Try again' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Sign in again' })).toHaveAttribute('href', signInHref)
    expect(replace).not.toHaveBeenCalled()
  })

  it('makes one attempt per Try again', async () => {
    const fetchMock = stubRefresh(unavailable, ok)
    const user = userEvent.setup()
    render(<RenewSession returnTo={returnTo} attempted={false} />)

    await user.click(await screen.findByRole('button', { name: 'Try again' }))

    await waitFor(() =>
      expect(replace).toHaveBeenCalledWith('/portal/records/5/indication?tab=1&_session_renewed=1'),
    )
    expect(fetchMock).toHaveBeenCalledTimes(2)
  })

  it('does not renew by itself when a renewal was already attempted', async () => {
    const fetchMock = stubRefresh(ok)
    const user = userEvent.setup()
    render(<RenewSession returnTo={returnTo} attempted />)

    expect(screen.getByRole('alert')).toHaveTextContent('We could not renew your session')
    expect(fetchMock).not.toHaveBeenCalled()

    await user.click(screen.getByRole('button', { name: 'Try again' }))

    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(1))
  })
})
