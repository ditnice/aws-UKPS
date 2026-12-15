'use client'

import { useActionState } from 'react'

import { Button } from '@/components/Button/Button'

import { updateWatchlistAction } from '../_actions/updateWatchlistAction'

type WatchlistButtonProps = { recordId: number; isOnWatchlist: boolean }

const WatchlistButton = ({ recordId, isOnWatchlist }: WatchlistButtonProps) => {
  const [result, formAction, isPending] = useActionState(
    () => updateWatchlistAction(recordId, !isOnWatchlist),
    undefined,
  )

  return (
    <form action={formAction}>
      <Button type="submit" variant="link" disabled={isPending}>
        {isOnWatchlist ? 'Remove from watchlist' : 'Add to watchlist'}
        <span className="visually-hidden"> for record {recordId}</span>
      </Button>
      {result?.status === 'error' && <p role="alert">{result.message}</p>}
    </form>
  )
}

export default WatchlistButton
