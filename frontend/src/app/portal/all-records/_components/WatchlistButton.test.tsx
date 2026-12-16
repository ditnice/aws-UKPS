import { act, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import {
  updateWatchlistAction,
  type UpdateWatchlistResult,
} from '../_actions/updateWatchlistAction'

import WatchlistButton from './WatchlistButton'

vi.mock('../_actions/updateWatchlistAction', () => ({ updateWatchlistAction: vi.fn() }))

let user: ReturnType<typeof userEvent.setup>

beforeEach(() => {
  user = userEvent.setup()
  vi.mocked(updateWatchlistAction).mockResolvedValue({ status: 'success' })
})

// The accessible name is computed without the space inside the hidden span, so allow none.
const buttonName = (label: string) => new RegExp(`^${label}\\s*for record 7$`)

describe('WatchlistButton', () => {
  it('offers to add a record that is not on the watchlist, naming the record', () => {
    render(<WatchlistButton recordId={7} isOnWatchlist={false} />)

    expect(screen.getByRole('button', { name: buttonName('Add to watchlist') })).toBeEnabled()
    expect(screen.getByText('for record 7')).toHaveClass('visually-hidden')
  })

  it('offers to remove a record that is on the watchlist, naming the record', () => {
    render(<WatchlistButton recordId={7} isOnWatchlist />)

    expect(screen.getByRole('button', { name: buttonName('Remove from watchlist') })).toBeEnabled()
  })

  it('asks for the record to be added when it is not on the watchlist', async () => {
    render(<WatchlistButton recordId={7} isOnWatchlist={false} />)

    await user.click(screen.getByRole('button', { name: buttonName('Add to watchlist') }))

    expect(updateWatchlistAction).toHaveBeenCalledExactlyOnceWith(7, true)
  })

  it('asks for the record to be removed when it is on the watchlist', async () => {
    render(<WatchlistButton recordId={7} isOnWatchlist />)

    await user.click(screen.getByRole('button', { name: buttonName('Remove from watchlist') }))

    expect(updateWatchlistAction).toHaveBeenCalledExactlyOnceWith(7, false)
  })

  it('shows no message when the update succeeds', async () => {
    render(<WatchlistButton recordId={7} isOnWatchlist={false} />)

    await user.click(screen.getByRole('button'))

    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('shows the error message when the update fails', async () => {
    vi.mocked(updateWatchlistAction).mockResolvedValue({
      status: 'error',
      message: 'There was a problem updating your watchlist. Please try again later.',
    })
    render(<WatchlistButton recordId={7} isOnWatchlist={false} />)

    await user.click(screen.getByRole('button'))

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'There was a problem updating your watchlist. Please try again later.',
    )
  })

  it('disables the button while the update is in progress', async () => {
    let finish: (result: UpdateWatchlistResult) => void = () => {}
    vi.mocked(updateWatchlistAction).mockReturnValue(
      new Promise((resolve) => {
        finish = resolve
      }),
    )
    render(<WatchlistButton recordId={7} isOnWatchlist={false} />)

    await user.click(screen.getByRole('button'))

    expect(screen.getByRole('button')).toBeDisabled()

    await act(async () => finish({ status: 'success' }))

    expect(screen.getByRole('button')).toBeEnabled()
  })
})
