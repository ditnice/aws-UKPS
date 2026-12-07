import { render, screen } from '@testing-library/react'
import { describe, it, expect } from 'vitest'

import { NewAuthenticationAlert } from './NewAuthenticationAlert'

describe('NewAuthenticationAlert', () => {
  it('renders the alert with the correct message', () => {
    render(<NewAuthenticationAlert />)

    expect(screen.getByRole('alert')).toHaveTextContent(
      'If you continue, your current authentication device will be removed',
    )
    expect(screen.getByRole('alert')).toHaveTextContent(
      'Setting up a new authentication device will replace your current method and you cannot undo this. You can change your authentication device at any time in manage my details.',
    )
  })

  it('links to the manage my details page', () => {
    render(<NewAuthenticationAlert />)

    const link = screen.getByRole('link', { name: /manage my details/i })

    expect(link).toHaveAttribute('href', '/portal/user/me')
  })
})
