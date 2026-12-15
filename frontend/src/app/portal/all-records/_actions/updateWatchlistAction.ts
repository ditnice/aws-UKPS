'use server'

import { revalidatePath } from 'next/cache'

import { addToWatchlist, removeFromWatchlist } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { positiveIdSchema } from '@/lib/validation/positiveId'

export type UpdateWatchlistResult = { status: 'success' } | { status: 'error'; message: string }

export const updateWatchlistAction = async (
  recordId: number,
  onWatchlist: boolean,
): Promise<UpdateWatchlistResult> => {
  const parsedId = positiveIdSchema.safeParse(recordId)
  if (!parsedId.success) {
    return { status: 'error', message: 'There was a problem updating your watchlist.' }
  }

  const options = { client: await createServerApiClient(), path: { recordId: parsedId.data } }
  const { error } = onWatchlist ? await addToWatchlist(options) : await removeFromWatchlist(options)

  if (error) {
    return {
      status: 'error',
      message: 'There was a problem updating your watchlist. Please try again later.',
    }
  }

  revalidatePath('/portal/all-records')
  return { status: 'success' }
}
