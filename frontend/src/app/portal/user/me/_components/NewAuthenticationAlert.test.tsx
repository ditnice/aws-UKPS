import { render, screen } from '@testing-library/react'
import { describe, it, expect } from 'vitest'

import { NewAuthenticationAlert } from './NewAuthenticationAlert'

describe('NewAuthenticationAlert', () => {
  it('renders the alert with the correct message', () => {
    render(<NewAuthenticationAlert />)

    expect(screen.getByRole('alert')).toHaveTextContent(
      'This will replace how you get your sign-in codes',
    )
    expect(screen.getByRole('alert')).toHaveTextContent(
      'Once you finish setting up your new method, you will no longer be able to use your current one to sign in. Your current method will keep working until then.',
    )
  })
})
