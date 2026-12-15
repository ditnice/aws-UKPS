import { revalidatePath } from 'next/cache'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { addToWatchlist, removeFromWatchlist } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'

import { updateWatchlistAction } from './updateWatchlistAction'

vi.mock('next/cache', () => ({ revalidatePath: vi.fn() }))
vi.mock('@/client/generated', () => ({ addToWatchlist: vi.fn(), removeFromWatchlist: vi.fn() }))
vi.mock('@/client/server-api', () => ({ createServerApiClient: vi.fn() }))

type ServerApiClient = Awaited<ReturnType<typeof createServerApiClient>>
type AddResult = Awaited<ReturnType<typeof addToWatchlist>>
type RemoveResult = Awaited<ReturnType<typeof removeFromWatchlist>>

const client = {} as ServerApiClient

const mockBackend = (result: Partial<AddResult & RemoveResult>) => {
  vi.mocked(addToWatchlist).mockResolvedValue(result as AddResult)
  vi.mocked(removeFromWatchlist).mockResolvedValue(result as RemoveResult)
}

beforeEach(() => {
  vi.mocked(createServerApiClient).mockResolvedValue(client)
  mockBackend({ data: undefined })
})

describe('updateWatchlistAction', () => {
  it('adds the record to the watchlist and revalidates the page', async () => {
    const result = await updateWatchlistAction(7, true)

    expect(result).toEqual({ status: 'success' })
    expect(addToWatchlist).toHaveBeenCalledExactlyOnceWith({ client, path: { recordId: 7 } })
    expect(removeFromWatchlist).not.toHaveBeenCalled()
    expect(revalidatePath).toHaveBeenCalledExactlyOnceWith('/portal/all-records')
  })

  it('removes the record from the watchlist and revalidates the page', async () => {
    const result = await updateWatchlistAction(7, false)

    expect(result).toEqual({ status: 'success' })
    expect(removeFromWatchlist).toHaveBeenCalledExactlyOnceWith({ client, path: { recordId: 7 } })
    expect(addToWatchlist).not.toHaveBeenCalled()
    expect(revalidatePath).toHaveBeenCalledExactlyOnceWith('/portal/all-records')
  })

  it.each([0, -1, 1.5])(
    'rejects the invalid record id %s before calling the backend',
    async (id) => {
      const result = await updateWatchlistAction(id, true)

      expect(result.status).toBe('error')
      expect(addToWatchlist).not.toHaveBeenCalled()
      expect(removeFromWatchlist).not.toHaveBeenCalled()
      expect(revalidatePath).not.toHaveBeenCalled()
    },
  )

  it.each([true, false])(
    'returns an error without revalidating when the backend fails (onWatchlist: %s)',
    async (onWatchlist) => {
      mockBackend({ error: {} })

      const result = await updateWatchlistAction(7, onWatchlist)

      expect(result).toEqual({
        status: 'error',
        message: 'There was a problem updating your watchlist. Please try again later.',
      })
      expect(revalidatePath).not.toHaveBeenCalled()
    },
  )
})
