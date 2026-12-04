import { render, screen } from '@testing-library/react'
import { describe, it, expect } from 'vitest'

import { NewAuthenticationAlert } from './NewAuthenticationAlert'

describe('NewAuthenticationAlert', () => {
  it('renders the alert with the correct message', () => {
    render(<NewAuthenticationAlert />)

    expect(screen.getByRole('alert')).toHaveTextContent(
      'If you continue, your current authentication device will be removed',
    )
  })
})
