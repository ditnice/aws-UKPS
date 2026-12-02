import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { errorMessages } from '@/lib/form/errorMessages'
import { router } from '@/test-utils/nextNavigation'

import { registrationAnswersStorageKey } from '../../_lib/registrationAnswers'

import { HeadOfficeAddressForm } from './HeadOfficeAddressForm'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

const continueHref = '/register-organisation/head-office-contact-details'

let user: ReturnType<typeof userEvent.setup>

beforeEach(() => {
  user = userEvent.setup()
})

afterEach(() => {
  sessionStorage.clear()
})

const savedAnswers = () => JSON.parse(sessionStorage.getItem(registrationAnswersStorageKey) ?? '{}')

const getAddressInput = () => screen.getByRole('textbox', { name: 'Head office address' })

const continueWith = async (address: string) => {
  if (address) await user.type(getAddressInput(), address)
  await user.click(screen.getByRole('button', { name: 'Continue' }))
}

describe('HeadOfficeAddressForm', () => {
  it('shows an empty text area', () => {
    render(<HeadOfficeAddressForm continueHref={continueHref} />)

    expect(getAddressInput()).toHaveValue('')
  })

  it.each(['', '   '])('shows an error when continuing with %j', async (address) => {
    render(<HeadOfficeAddressForm continueHref={continueHref} />)

    await continueWith(address)

    expect(screen.getByText(errorMessages.headOfficeAddressRequired)).toBeInTheDocument()
    expect(router.push).not.toHaveBeenCalled()
    expect(sessionStorage.getItem(registrationAnswersStorageKey)).toBeNull()
  })

  it('rechecks the address when the user leaves the field after a failed continue', async () => {
    render(<HeadOfficeAddressForm continueHref={continueHref} />)

    await continueWith('')
    await user.type(getAddressInput(), '1 High Street')

    expect(screen.getByText(errorMessages.headOfficeAddressRequired)).toBeInTheDocument()

    await user.tab()

    expect(screen.queryByText(errorMessages.headOfficeAddressRequired)).not.toBeInTheDocument()
  })

  it('saves the address alongside earlier answers and continues', async () => {
    sessionStorage.setItem(
      registrationAnswersStorageKey,
      JSON.stringify({ organisationType: 'horizon-scanning', organisationName: 'Acme Ltd' }),
    )
    render(<HeadOfficeAddressForm continueHref={continueHref} />)

    await continueWith('1 High Street{Enter}London{Enter}SW1A 1AA')

    expect(router.push).toHaveBeenCalledWith('/register-organisation/head-office-contact-details')
    expect(savedAnswers()).toEqual({
      organisationType: 'horizon-scanning',
      organisationName: 'Acme Ltd',
      headOfficeAddress: '1 High Street\nLondon\nSW1A 1AA',
    })
  })

  it('shows the saved answer', () => {
    sessionStorage.setItem(
      registrationAnswersStorageKey,
      JSON.stringify({ headOfficeAddress: '1 High Street\nLondon' }),
    )
    render(<HeadOfficeAddressForm continueHref={continueHref} />)

    expect(getAddressInput()).toHaveValue('1 High Street\nLondon')
  })
})
